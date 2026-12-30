using System.Threading;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Turns the classes that a change can affect into the tests to run, or answers the request when there are none.
    /// </summary>
    internal static class RunTestsAffectedResolver
    {
        internal static async Task<RunTestsExecutionTarget> ResolveAsync(
            RunTestsSchema parameters,
            TestExecutionService executionService,
            CancellationToken ct)
        {
            (RunTestsAffectedSelection selection, string errorMessage) = await RunTestsAffectedSelection
                .TryCreateAsync(parameters, executionService, ct)
                .ConfigureAwait(false);
            if (errorMessage != null)
            {
                return RunTestsExecutionTarget.Stop(
                    RunTestsUseCase.CreateFailureResponse(errorMessage, RunTestsUseCase.NoHotReloadChangesObserved));
            }

            // Why a mode without any test goes on: the run tells the caller which test setup is missing. A command for both
            // modes needs that only when the other one has no test either.
            bool isSetupKnown = selection.ModeHasTests || (parameters.CoversOtherMode && selection.OtherModeHasTests);
            if (selection.Tests.Count == 0 && isSetupKnown)
            {
                return RunTestsExecutionTarget.Stop(
                    RunTestsResponse.CreateNothingAffected(parameters.TestMode, selection.Report));
            }

            return RunTestsExecutionTarget.RunAffected(selection.CreateFilter(), selection.Report);
        }
    }
}
