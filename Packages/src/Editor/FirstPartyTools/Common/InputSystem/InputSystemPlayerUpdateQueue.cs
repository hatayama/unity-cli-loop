#nullable enable
#if ULOOP_HAS_INPUT_SYSTEM
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Holds device state writes made around a pause and applies them after the pause, at the start of the first
    /// input update that gameplay reads, before gameplay reads input in that frame.
    /// </summary>
    // Why not write right away: after an Editor input update the Input System keeps the Editor's copy of each device
    // current until the next player loop starts. A write made then is compared against that copy, so gameplay never
    // sees it as a release edge and a cached isPressed can stay true. At the start of a player update the gameplay
    // copy is current, and the write is stamped with the update step that gameplay's Update reads.
    internal sealed class InputSystemPlayerUpdateQueue
    {
        private readonly List<PendingWrite> _pending = new List<PendingWrite>();
        private readonly Func<bool> _isPaused;
        private readonly Action<InputUpdateType> _runExplicitUpdate;
        private int _explicitUpdateDepth;
        private bool _explicitUpdateDeliversInput;
        private bool _updateTookWrites;
        private bool _subscribed;

        public InputSystemPlayerUpdateQueue(Func<bool> isPaused, Action<InputUpdateType> runExplicitUpdate)
        {
            _isPaused = isPaused ?? throw new ArgumentNullException(nameof(isPaused));
            _runExplicitUpdate = runExplicitUpdate ?? throw new ArgumentNullException(nameof(runExplicitUpdate));
        }

        public void Enqueue(InputDevice device, Action apply)
        {
            if (device == null)
            {
                throw new ArgumentNullException(nameof(device));
            }

            if (apply == null)
            {
                throw new ArgumentNullException(nameof(apply));
            }

            // Why fail fast: the queue and the Input System callbacks it registers are main-thread only, and a
            // release continuation can resume on a pool thread.
            if (!MainThreadSwitcher.IsMainThread)
            {
                throw new InvalidOperationException("Input state writes must be queued on the Unity main thread.");
            }

            // Why fail fast: no player update runs outside Play Mode, so the write would wait for the next Play Mode
            // and land there.
            if (!EditorApplication.isPlaying)
            {
                throw new InvalidOperationException("Input state writes can only be queued in Play Mode.");
            }

            _pending.Add(new PendingWrite(device, apply));
            Subscribe();
        }

        /// <summary>
        /// Marks the start of an input update that the simulation runs itself. deliversInput is true when the
        /// project's update mode has no player-loop input update, so updates like this one are how simulated input
        /// reaches gameplay.
        /// </summary>
        public void EnterExplicitUpdate(bool deliversInput)
        {
            if (_explicitUpdateDepth == 0)
            {
                _explicitUpdateDeliversInput = deliversInput;
            }

            _explicitUpdateDepth++;
        }

        /// <summary>
        /// Marks the end of the input update started by EnterExplicitUpdate.
        /// </summary>
        public void ExitExplicitUpdate()
        {
            if (_explicitUpdateDepth == 0)
            {
                throw new InvalidOperationException("ExitExplicitUpdate must follow EnterExplicitUpdate.");
            }

            _explicitUpdateDepth--;
        }

        /// <summary>
        /// Drops every queued write and stops listening for updates.
        /// </summary>
        public void DropAll()
        {
            _pending.Clear();
            Unsubscribe();
        }

        private void OnBeforeUpdate()
        {
            if (!InputUpdateTypeResolver.IsMatch(InputState.currentUpdateType, InputUpdateTypeResolver.Resolve()))
            {
                return;
            }

            // Why skip: when gameplay's input updates run in the player loop, gameplay reads the next player-loop
            // step, not the one an explicit update runs, so a release applied here never shows as a release edge.
            if (_explicitUpdateDepth > 0 && !_explicitUpdateDeliversInput)
            {
                return;
            }

            _updateTookWrites = true;
            ApplyPending();
        }

        // Why: in Manual update mode, and in Fixed update mode at a time scale of zero, no player-loop input update
        // ever applies the writes. The simulation delivers presses through an explicit update there, and a queued
        // write goes the same way once the pause ends.
        private void OnEditorUpdate()
        {
            if (_pending.Count == 0
                || !EditorApplication.isPlaying
                || _isPaused()
                || !InputUpdateTypeResolver.RequiresExplicitUpdate())
            {
                return;
            }

            _updateTookWrites = false;
            _runExplicitUpdate(InputUpdateTypeResolver.Resolve());
            // Why stop when the update took the writes: if one of them threw, the ones behind it wait for the next
            // update, as they do everywhere else, instead of being forced through below.
            if (_updateTookWrites)
            {
                return;
            }

            // Why: without Game view focus the explicit update runs as an Editor update, which no write matches.
            // Presses fall back to writing directly and then updating, and so do these.
            ApplyPending();
            _runExplicitUpdate(InputUpdateTypeResolver.Resolve());
        }

        // Why one write at a time: if one throws, the writes behind it stay queued for the next update instead of
        // being lost.
        private void ApplyPending()
        {
            try
            {
                while (_pending.Count > 0)
                {
                    PendingWrite write = _pending[0];
                    _pending.RemoveAt(0);
                    if (!IsInCurrentInputSystem(write.Device))
                    {
                        continue;
                    }

                    write.Apply();
                }
            }
            finally
            {
                if (_pending.Count == 0)
                {
                    Unsubscribe();
                }
            }
        }

        // Why compare with the device the Input System knows by this id: a device keeps reporting added after the
        // Input System that owned it is replaced, which tests do, and a write to it would land in the state memory
        // of whichever device the current Input System keeps there.
        private static bool IsInCurrentInputSystem(InputDevice device)
        {
            return device.added && ReferenceEquals(InputSystem.GetDeviceById(device.deviceId), device);
        }

        private void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            // Why also on entering Edit Mode: a release can still be queued while Play Mode is ending, after the
            // writes were dropped on leaving it.
            if (state != PlayModeStateChange.ExitingPlayMode && state != PlayModeStateChange.EnteredEditMode)
            {
                return;
            }

            // Why drop: no player update runs after Play Mode, and leaving Play Mode resets the simulated devices.
            DropAll();
        }

        private void Subscribe()
        {
            // Why register again on every write: tests replace the Input System, and a callback left on a replaced
            // one never runs again.
            InputSystem.onBeforeUpdate -= OnBeforeUpdate;
            InputSystem.onBeforeUpdate += OnBeforeUpdate;
            if (_subscribed)
            {
                return;
            }

            EditorApplication.update += OnEditorUpdate;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            InputSystem.onBeforeUpdate -= OnBeforeUpdate;
            if (!_subscribed)
            {
                return;
            }

            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            _subscribed = false;
        }

        private readonly struct PendingWrite
        {
            public PendingWrite(InputDevice device, Action apply)
            {
                Device = device;
                Apply = apply;
            }

            public InputDevice Device { get; }

            public Action Apply { get; }
        }
    }
}
#endif
