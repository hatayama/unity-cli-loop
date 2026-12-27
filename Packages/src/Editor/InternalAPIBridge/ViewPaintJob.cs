using System;
using System.Runtime.ExceptionServices;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.InternalAPIBridge
{
    /// <summary>
    /// Rendering code that a view runs once during its next repaint. The view calls <see cref="RunDuringRepaint"/> from
    /// its OnGUI, and the code that asked for the repaint calls <see cref="ThrowUnlessFinished"/> after it.
    /// </summary>
    public sealed class ViewPaintJob
    {
        private readonly Action _render;
        private ExceptionDispatchInfo _failure;

        /// <summary>
        /// Whether a repaint has run the rendering code, even when the code threw.
        /// </summary>
        public bool HasStarted { get; private set; }

        /// <param name="render">Rendering code; it may change the GUI state, which is put back afterwards</param>
        public ViewPaintJob(Action render)
        {
            _render = render ?? throw new ArgumentNullException(nameof(render));
        }

        /// <summary>
        /// Runs the rendering code when the current GUI event is a repaint, and only the first time.
        /// </summary>
        public void RunDuringRepaint()
        {
            if (HasStarted || Event.current.type != EventType.Repaint)
            {
                return;
            }

            HasStarted = true;
            // Why save the state: a camera render can run the scene's OnGUI, which would otherwise replace the GUI state
            // of this paint. Unity's own Play Mode view does the same.
            SavedGUIState savedState = SavedGUIState.Create();
            try
            {
                _render();
            }
            catch (Exception exception)
            {
                // Why not let it through: native code calls OnGUI and only logs an exception from it, so the code that
                // asked for the repaint would take the failed render for a finished one.
                _failure = ExceptionDispatchInfo.Capture(exception);
            }
            finally
            {
                savedState.ApplyAndForget();
            }
        }

        /// <summary>
        /// Rethrows the exception of the rendering code, or throws when the view never ran it.
        /// </summary>
        public void ThrowUnlessFinished()
        {
            _failure?.Throw();
            if (!HasStarted)
            {
                throw new InvalidOperationException("Unity did not repaint the view, so nothing was rendered.");
            }
        }
    }
}
