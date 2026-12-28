using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Completes the category filter of a run with the tests the Test Framework may overlook, or answers the
    /// request when no test has the category.
    /// </summary>
    // Why read the tests first: Test Framework versions differ in which tests a category selects, and a run has to
    // select the same ones in every version, and the same ones that --list-only shows.
    internal static class RunTestsCategoryResolver
    {
        internal static async Task<RunTestsExecutionTarget> ResolveAsync(
            RunTestsSchema parameters,
            TestExecutionFilter categoryFilter,
            TestExecutionService executionService,
            CancellationToken ct)
        {
            RunTestsUnfilteredTestListResult existing = await executionService.RetrieveUnfilteredTestListAsync(
                parameters.TestMode,
                TimeSpan.FromSeconds(parameters.TimeoutSeconds),
                ct).ConfigureAwait(false);
            if (!existing.Retrieved)
            {
                return RunTestsExecutionTarget.Stop(RunTestsUseCase.CreateFailureResponse(
                    string.Format(
                        CultureInfo.InvariantCulture,
                        RunTestsConstants.TestListNotRetrievedMessageFormat,
                        parameters.TestMode,
                        parameters.TimeoutSeconds),
                    RunTestsUseCase.NoHotReloadChangesObserved));
            }

            RunTestsCategorySelection selection =
                RunTestsCategorySelection.Create(existing.Tests, categoryFilter.FilterValue);
            if (selection.Tests.Count == 0)
            {
                RunTestsResponse response = RunTestsResponse.CreateNoTestsFound();
                RunTestsUnfilteredFilterEcho.ApplyIfRetrieved(
                    response,
                    parameters.FilterType,
                    parameters.FilterValue,
                    existing);
                return RunTestsExecutionTarget.Stop(response);
            }

            return RunTestsExecutionTarget.Run(
                TestExecutionFilter.ByCategory(categoryFilter.FilterValue, selection.NamesToAdd),
                null);
        }
    }
}
