using System.Threading;
using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Bundled tool entry point for Unity Test Runner execution, and for listing the tests without running them.
    /// </summary>
    [UnityCliLoopTool]
    public class RunTestsTool : UnityCliLoopTool<RunTestsSchema, UnityCliLoopToolResponse>
    {
        public override string ToolName => UnityCliLoopConstants.TOOL_NAME_RUN_TESTS;

        protected override async Task<UnityCliLoopToolResponse> ExecuteAsync(RunTestsSchema parameters, CancellationToken ct)
        {
            if (parameters.ListOnly)
            {
                RunTestsListUseCase listUseCase = RunTestsListUseCase.CreateForProject();
                return await listUseCase.ExecuteAsync(parameters, ct).ConfigureAwait(false);
            }

            RunTestsUseCase useCase = new();
            return await useCase.ExecuteAsync(parameters, ct).ConfigureAwait(false);
        }
    }
}
