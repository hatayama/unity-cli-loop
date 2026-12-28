#if ULOOP_HAS_INPUT_SYSTEM
#nullable enable
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies that the tools driving the Input System refuse to run when Active Input Handling leaves it off.
    /// </summary>
    public sealed class ActiveInputHandlingRequirementTests
    {
        /// <summary>
        /// Verifies every simulate-keyboard action is refused with the reason, also in EditMode where the PlayMode check would fail too.
        /// </summary>
        [Test]
        public void SimulateKeyboard_WhenInputSystemIsOff_RefusesEveryAction(
            [Values] UnityCliLoopKeyboardAction action)
        {
            SimulateKeyboardResponse response = RunToCompletion(
                new SimulateKeyboardUseCase(isInputSystemEnabled: false).ExecuteAsync(
                    new SimulateKeyboardSchema { Action = action, Key = "Space" },
                    CancellationToken.None));

            AssertRefused("simulate-keyboard", response.Success, response.RejectedBeforeExecution, response.Message);
            Assert.That(response.Action, Is.EqualTo(action.ToString()));
        }

        /// <summary>
        /// Verifies every simulate-mouse-input action is refused with the reason.
        /// </summary>
        [Test]
        public void SimulateMouseInput_WhenInputSystemIsOff_RefusesEveryAction(
            [Values] UnityCliLoopMouseInputAction action)
        {
            SimulateMouseInputResponse response = RunToCompletion(
                new SimulateMouseInputUseCase(isInputSystemEnabled: false).ExecuteAsync(
                    new SimulateMouseInputSchema { Action = action },
                    CancellationToken.None));

            AssertRefused("simulate-mouse-input", response.Success, response.RejectedBeforeExecution, response.Message);
            Assert.That(response.Action, Is.EqualTo(action.ToString()));
        }

        /// <summary>
        /// Verifies every replay-input action is refused with the reason, including status, which would otherwise succeed.
        /// </summary>
        [Test]
        public void ReplayInput_WhenInputSystemIsOff_RefusesEveryAction(
            [Values] ReplayInputAction action)
        {
            ReplayInputResponse response = RunToCompletion(
                new ReplayInputUseCase(isInputSystemEnabled: false).ReplayInputAsync(
                    new ReplayInputSchema { Action = action },
                    CancellationToken.None));

            AssertRefused("replay-input", response.Success, response.RejectedBeforeExecution, response.Message);
            Assert.That(response.Action, Is.EqualTo(action.ToString()));
        }

        /// <summary>
        /// Verifies simulate-mouse-input --dry-run gives the same answer whether the Input System is on or off.
        /// </summary>
        [Test]
        public void SimulateMouseInputDryRun_WhenInputSystemIsOff_StillAnswers()
        {
            SimulateMouseInputResponse whenOff = RunToCompletion(
                new SimulateMouseInputUseCase(isInputSystemEnabled: false).ExecuteAsync(
                    new SimulateMouseInputSchema { DryRun = true, X = 1, Y = 1 },
                    CancellationToken.None));
            SimulateMouseInputResponse whenOn = RunToCompletion(
                new SimulateMouseInputUseCase(isInputSystemEnabled: true).ExecuteAsync(
                    new SimulateMouseInputSchema { DryRun = true, X = 1, Y = 1 },
                    CancellationToken.None));

            Assert.That(whenOff.Message, Is.EqualTo(whenOn.Message));
            Assert.That(whenOff.RejectedBeforeExecution, Is.False);
        }

        /// <summary>
        /// Verifies an enabled Input System leaves the PlayMode check as the reason for a refusal in EditMode.
        /// </summary>
        [Test]
        public void SimulateKeyboard_WhenInputSystemIsOn_ReachesThePlayModeCheck()
        {
            SimulateKeyboardResponse response = RunToCompletion(
                new SimulateKeyboardUseCase(isInputSystemEnabled: true).ExecuteAsync(
                    new SimulateKeyboardSchema { Action = UnityCliLoopKeyboardAction.Press, Key = "Space" },
                    CancellationToken.None));

            Assert.That(response.Message, Is.EqualTo(PlayModeToolPreflightService.PlayModeNotActiveMessage));
        }

        private static void AssertRefused(string toolName, bool? success, bool rejectedBeforeExecution, string message)
        {
            Assert.That(message, Does.StartWith(toolName));
            Assert.That(message, Does.Contain("Active Input Handling"));
            Assert.That(message, Does.Contain("'Input Manager (Old)'"));
            Assert.That(message, Does.Contain("'Input System Package (New)' or 'Both'"));
            Assert.That(message, Does.Contain("restart the Editor"));
            Assert.That(message, Does.Contain("simulate-mouse-ui"));
            Assert.That(success, Is.False);
            Assert.That(rejectedBeforeExecution, Is.True);
        }

        // Why not await or block: the refusal comes before any real await, so the task is already complete, and
        // blocking on a regression would hang the Editor.
        private static TResponse RunToCompletion<TResponse>(Task<TResponse> execution)
        {
            Assert.That(execution.IsCompleted, Is.True, "The use case must answer before awaiting anything.");
            return execution.GetAwaiter().GetResult();
        }
    }
}
#endif
