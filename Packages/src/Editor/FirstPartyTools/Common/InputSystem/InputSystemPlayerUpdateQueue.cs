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
    /// Holds device state writes until the next player input update and applies them at its start, before gameplay
    /// reads input in that frame.
    /// </summary>
    // Why not write right away: after an Editor input update the Input System keeps the Editor's copy of each device
    // current until the next player loop starts. A write made then is compared against that copy, so gameplay never
    // sees it as a release edge and a cached isPressed can stay true. At the start of a player update the gameplay
    // copy is current, and the write is stamped with the update step that gameplay's Update reads.
    internal sealed class InputSystemPlayerUpdateQueue
    {
        private readonly List<Action> _pending = new List<Action>();
        private bool _subscribed;

        public int PendingCount => _pending.Count;

        public void Enqueue(Action apply)
        {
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

            _pending.Add(apply);
            Subscribe();
        }

        private void OnBeforeUpdate()
        {
            if (!InputUpdateTypeResolver.IsMatch(InputState.currentUpdateType, InputUpdateTypeResolver.Resolve()))
            {
                return;
            }

            // Why one write at a time: if one throws, the writes behind it stay queued for the next player update
            // instead of being lost.
            while (_pending.Count > 0)
            {
                Action apply = _pending[0];
                _pending.RemoveAt(0);
                apply();
            }

            Unsubscribe();
        }

        private void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingPlayMode)
            {
                return;
            }

            // Why drop: no player update runs after Play Mode, and leaving Play Mode resets the simulated devices.
            _pending.Clear();
            Unsubscribe();
        }

        private void Subscribe()
        {
            if (_subscribed)
            {
                return;
            }

            InputSystem.onBeforeUpdate += OnBeforeUpdate;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed)
            {
                return;
            }

            InputSystem.onBeforeUpdate -= OnBeforeUpdate;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            _subscribed = false;
        }
    }
}
#endif
