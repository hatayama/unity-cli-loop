using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the screenshot tool sends requests with a camera to the capture of that camera.
    /// </summary>
    public sealed class ScreenshotToolCameraRoutingTests
    {
        /// <summary>
        /// Verifies a request with Camera reaches the camera capture, also when it asks for a prefab as well: that capture
        /// refuses the pair, while the others would ignore the camera.
        /// </summary>
        [Test]
        public void ExecuteAsync_WithACamera_RoutesToTheCameraCapture()
        {
            Task<UnityCliLoopToolResponse> task = new ScreenshotTool().ExecuteAsync(
                JObject.Parse("{\"Camera\":\"Main Camera\",\"PrefabPath\":\"Assets/Nope.prefab\"}"),
                CancellationToken.None);

            Assert.That(task.IsFaulted, Is.True);
            Assert.That(task.Exception.InnerException, Is.TypeOf<UnityCliLoopToolParameterValidationException>());
            Assert.That(task.Exception.InnerException.Message, Does.Contain("--prefab-path cannot be combined with --camera"));
        }
    }
}
