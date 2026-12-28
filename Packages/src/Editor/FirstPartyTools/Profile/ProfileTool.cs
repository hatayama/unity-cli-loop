using System.Threading;
using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Measures where the time and the garbage of Play Mode come from.
    /// </summary>
    [UnityCliLoopTool]
    public sealed class ProfileTool : UnityCliLoopTool<ProfileSchema, ProfileResponse>
    {
        public override string ToolName => UnityCliLoopConstants.TOOL_NAME_PROFILE;

        protected override Task<ProfileResponse> ExecuteAsync(ProfileSchema parameters, CancellationToken ct)
        {
            ProfileUseCase useCase = new ProfileUseCase(ProfileService.Host, new SessionProfileAnswerStore());
            return useCase.ExecuteAsync(parameters, ct);
        }
    }
}
