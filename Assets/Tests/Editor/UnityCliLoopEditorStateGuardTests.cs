using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.Application;
using io.github.hatayama.UnityCliLoop.Domain;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Test fixture that verifies the editor state guard turns busy readiness decisions into busy exceptions.
    /// </summary>
    public sealed class UnityCliLoopEditorStateGuardTests
    {
        /// <summary>
        /// Verifies a guarded tool requested during compilation is rejected with the compile operation and
        /// each editor-state flag reported in its own exception property.
        /// The two cases together give every pair of flags differing values, so swapping any two flags fails.
        /// </summary>
        [TestCase(true, false, true, false)]
        [TestCase(true, false, false, true)]
        public void Validate_WhenGuardedToolRequestedWhileCompiling_ThrowsBusyForUnityCompile(
            bool isCompiling,
            bool isUpdating,
            bool isPlaying,
            bool isPaused)
        {
            ScriptedEditorRuntimeStatePort editorState =
                new ScriptedEditorRuntimeStatePort(isCompiling, isUpdating, isPlaying, isPaused);

            UnityCliLoopToolBusyException exception = Assert.Throws<UnityCliLoopToolBusyException>(
                () => UnityCliLoopEditorStateGuard.Validate(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE, editorState));

            Assert.That(exception.RunningToolName, Is.EqualTo("unity-compile"));
            Assert.That(exception.RequestedToolName, Is.EqualTo(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE));
            Assert.That(exception.IsCompiling, Is.EqualTo(isCompiling));
            Assert.That(exception.IsUpdating, Is.EqualTo(isUpdating));
            Assert.That(exception.IsPlaying, Is.EqualTo(isPlaying));
            Assert.That(exception.IsPaused, Is.EqualTo(isPaused));
            Assert.That(exception.IsCompileHeldUntilPlayModeEnds, Is.False);
        }

        /// <summary>
        /// Verifies a guarded tool refused while Unity holds a compile until Play Mode ends reports the hold, so the
        /// CLI can name the command that ends it.
        /// </summary>
        [Test]
        public void Validate_WhenDynamicCodeRequestedWhileCompileHeld_ThrowsBusyReportingTheHold()
        {
            ScriptedEditorRuntimeStatePort editorState = new ScriptedEditorRuntimeStatePort(true, false, true, false)
            {
                IsCompileHeldUntilPlayModeEnds = true
            };

            UnityCliLoopToolBusyException exception = Assert.Throws<UnityCliLoopToolBusyException>(
                () => UnityCliLoopEditorStateGuard.Validate(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE, editorState));

            Assert.That(exception.IsCompileHeldUntilPlayModeEnds, Is.True);
        }

        /// <summary>
        /// Verifies a guarded tool requested while the editor is idle passes validation.
        /// </summary>
        [Test]
        public void Validate_WhenGuardedToolRequestedWhileIdle_DoesNotThrow()
        {
            ScriptedEditorRuntimeStatePort editorState = new ScriptedEditorRuntimeStatePort(false, false, false, false);

            Assert.That(
                () => UnityCliLoopEditorStateGuard.Validate(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE, editorState),
                Throws.Nothing);
        }

        /// <summary>
        /// Verifies control-play-mode passes while Unity holds a compile until Play Mode ends, which needs the
        /// guard to hand the port's held-compile flag to the readiness policy.
        /// </summary>
        [Test]
        public void Validate_WhenPlayModeControlRequestedWhilePlayingWithCompileHeld_DoesNotThrow()
        {
            ScriptedEditorRuntimeStatePort editorState = new ScriptedEditorRuntimeStatePort(true, false, true, false)
            {
                IsCompileHeldUntilPlayModeEnds = true
            };

            Assert.That(
                () => UnityCliLoopEditorStateGuard.Validate(UnityCliLoopConstants.TOOL_NAME_CONTROL_PLAY_MODE, editorState),
                Throws.Nothing);
        }

        /// <summary>
        /// Test support type that reports a fixed editor runtime state.
        /// </summary>
        private sealed class ScriptedEditorRuntimeStatePort : IEditorRuntimeStatePort
        {
            public ScriptedEditorRuntimeStatePort(bool isCompiling, bool isUpdating, bool isPlaying, bool isPaused)
            {
                IsCompiling = isCompiling;
                IsUpdating = isUpdating;
                IsPlaying = isPlaying;
                IsPaused = isPaused;
            }

            public bool IsCompiling { get; }
            public bool IsCompileHeldUntilPlayModeEnds { get; set; }
            public bool IsUpdating { get; }
            public bool IsPlaying { get; }
            public bool IsPaused { get; }
        }
    }
}
