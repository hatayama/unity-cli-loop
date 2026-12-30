using System.Threading;
using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Bundled tool entry point for Unity Editor screenshots.
    /// </summary>
    [UnityCliLoopTool]
    public class ScreenshotTool : UnityCliLoopTool<ScreenshotSchema, ScreenshotResponse>
    {
        public override string ToolName => "screenshot";

        protected override async Task<ScreenshotResponse> ExecuteAsync(ScreenshotSchema parameters, CancellationToken ct)
        {
            // Camera and prefab captures bypass ScreenshotUseCase, which resolves the capture mode from the window name and
            // the Editor state.
            if (!string.IsNullOrEmpty(parameters.Camera))
            {
                CameraScreenshotUseCase cameraUseCase = new();
                return await cameraUseCase.CaptureAsync(parameters, ct).ConfigureAwait(false);
            }

            if (!string.IsNullOrEmpty(parameters.PrefabPath))
            {
                PrefabScreenshotUseCase prefabUseCase = new();
                return await prefabUseCase.CaptureAsync(parameters, ct).ConfigureAwait(false);
            }

            ScreenshotUseCase useCase = new();
            return await useCase.CaptureAsync(parameters, ct).ConfigureAwait(false);
        }
    }
}
