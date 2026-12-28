#nullable enable
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Test fixture that verifies Screenshot Use Case parameter validation.
    /// </summary>
    public class ScreenshotUseCaseTests
    {
        [Test]
        public async Task ExecuteAsync_WhenRaycastLayerMaskIsSetWithoutRaycastGrid_ShouldThrowValidationException()
        {
            // Tests that setting RaycastLayerMask without AnnotateRaycastGrid fails validation.
            JObject parameters = new JObject
            {
                ["RaycastLayerMask"] = "Default"
            };

            // Why not Assert.ThrowsAsync: it blocks the main thread synchronously in this NUnit version.
            try
            {
                await UncanceledAwaits.AwaitValueAsync(ExecuteScreenshot(parameters));
                Assert.Fail("Expected UnityCliLoopToolParameterValidationException.");
            }
            catch (UnityCliLoopToolParameterValidationException exception)
            {
                Assert.That(exception.Message, Does.Contain("RaycastLayerMask requires AnnotateRaycastGrid=true"));
            }
        }

        [Test]
        public async Task ExecuteAsync_WhenElementsOnlyHasNoAnnotationMode_ShouldThrowValidationException()
        {
            // Tests that ElementsOnly without AnnotateElements or AnnotateRaycastGrid fails validation.
            JObject parameters = new JObject
            {
                ["CaptureMode"] = "rendering",
                ["ElementsOnly"] = true
            };

            // Why not Assert.ThrowsAsync: it blocks the main thread synchronously in this NUnit version.
            try
            {
                await UncanceledAwaits.AwaitValueAsync(ExecuteScreenshot(parameters));
                Assert.Fail("Expected UnityCliLoopToolParameterValidationException.");
            }
            catch (UnityCliLoopToolParameterValidationException exception)
            {
                Assert.That(
                    exception.Message,
                    Does.Contain("ElementsOnly requires AnnotateElements=true or AnnotateRaycastGrid=true"));
            }
        }

        [Test]
        public async Task ExecuteAsync_WhenElementsOnlyUsesRaycastGrid_ShouldPassValidation()
        {
            // Tests that ElementsOnly combined with AnnotateRaycastGrid passes validation
            // (PlayMode is unavailable in EditMode, so capture itself no-ops after validation).
            JObject parameters = new JObject
            {
                ["CaptureMode"] = "rendering",
                ["AnnotateRaycastGrid"] = true,
                ["ElementsOnly"] = true
            };

            UnityCliLoopToolResponse response = await ExecuteScreenshot(parameters);

            Assert.That(response, Is.InstanceOf<ScreenshotResponse>());
        }

        [Test]
        public async Task ExecuteAsync_WhenRaycastLayerMaskContainsUnknownLayer_ShouldThrowValidationException()
        {
            // Tests that an unrecognized layer name in RaycastLayerMask fails validation with the layer name in the message.
            JObject parameters = new JObject
            {
                ["CaptureMode"] = "rendering",
                ["AnnotateRaycastGrid"] = true,
                ["RaycastLayerMask"] = "MissingLayerForTest"
            };

            // Why not Assert.ThrowsAsync: it blocks the main thread synchronously in this NUnit version.
            try
            {
                await UncanceledAwaits.AwaitValueAsync(ExecuteScreenshot(parameters));
                Assert.Fail("Expected UnityCliLoopToolParameterValidationException.");
            }
            catch (UnityCliLoopToolParameterValidationException exception)
            {
                Assert.That(exception.Message, Does.Contain("unknown layer name"));
                Assert.That(exception.Message, Does.Contain("MissingLayerForTest"));
            }
        }

        /// <summary>
        /// What: omitted CaptureMode deserializes to auto so Play Mode can resolve it to rendering.
        /// </summary>
        [Test]
        public void ConvertToSchema_WhenCaptureModeIsOmitted_DefaultsToAuto()
        {
            JObject parameters = new JObject();

            ScreenshotSchema schema = DeserializeScreenshotSchema(parameters);

            Assert.That(schema.CaptureMode, Is.EqualTo(CaptureMode.auto));
        }

        /// <summary>
        /// What: outside Play Mode, each option that reads the running game says it needs Play Mode and how to start it.
        /// </summary>
        [TestCase("AnnotateElements", "--annotate-elements")]
        [TestCase("AnnotateRaycastGrid", "--annotate-raycast-grid")]
        public async Task ExecuteAsync_WhenAnAnnotationIsRequestedOutsidePlayMode_NamesTheCommandThatStartsIt(
            string parameter,
            string option)
        {
            JObject parameters = new JObject { [parameter] = true };

            ScreenshotResponse response = (ScreenshotResponse)await UncanceledAwaits.AwaitValueAsync(ExecuteScreenshot(parameters));

            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Does.StartWith(option + " works only in Play Mode"));
            Assert.That(response.Message, Does.Contain("uloop control-play-mode --action Play"));
        }

        /// <summary>
        /// What: a rendering capture shows only the game, so naming another window with it is an error, under both names
        /// of the mode.
        /// </summary>
        [TestCase("rendering")]
        [TestCase("GameView")]
        public async Task ExecuteAsync_WhenRenderingNamesAnotherWindow_ShouldThrowValidationException(string captureMode)
        {
            JObject parameters = new JObject { ["CaptureMode"] = captureMode, ["WindowName"] = "Inspector" };

            string message = await ReadValidationMessageAsync(ExecuteScreenshot(parameters));

            Assert.That(message, Does.Contain("'Inspector'"));
            Assert.That(message, Does.Contain("--window-name"));
            Assert.That(message, Does.Contain("--capture-mode"));
        }

        /// <summary>
        /// What: the options that work on the game's picture refuse another window's name, whatever the capture mode, and
        /// say to drop the name.
        /// </summary>
        [TestCase("AnnotateElements", "--annotate-elements", "auto")]
        [TestCase("AnnotateRaycastGrid", "--annotate-raycast-grid", "auto")]
        [TestCase("ElementsOnly", "--elements-only", "auto")]
        [TestCase("AnnotateElements", "--annotate-elements", "rendering")]
        [TestCase("AnnotateElements", "--annotate-elements", "window")]
        public async Task CaptureAsync_WhenAGameOnlyOptionNamesAnotherWindow_ShouldThrowValidationException(
            string parameter,
            string option,
            string captureMode)
        {
            JObject parameters = new JObject
            {
                [parameter] = true,
                ["CaptureMode"] = captureMode,
                ["WindowName"] = "Console"
            };
            ScreenshotSchema schema = DeserializeScreenshotSchema(parameters);
            ScreenshotUseCase useCase = new ScreenshotUseCase(new PlayingStateReader());

            string message = await ReadValidationMessageAsync(useCase.CaptureAsync(schema, CancellationToken.None));

            Assert.That(message, Does.StartWith(option));
            Assert.That(message, Does.Contain("'Console'"));
            Assert.That(message, Does.Contain("Drop --window-name"));
        }

        /// <summary>
        /// What: explicit window + annotate-elements is rejected in Play Mode, because the annotations need the game's picture.
        /// </summary>
        [Test]
        public async Task CaptureAsync_WhenWindowSpecifiedWithAnnotateElementsWhilePlaying_ShouldThrowValidationException()
        {
            JObject parameters = new JObject
            {
                ["CaptureMode"] = "window",
                ["AnnotateElements"] = true
            };
            ScreenshotSchema schema = DeserializeScreenshotSchema(parameters);
            ScreenshotUseCase useCase = new ScreenshotUseCase(new PlayingStateReader());

            string message = await ReadValidationMessageAsync(useCase.CaptureAsync(schema, CancellationToken.None));

            Assert.That(message, Does.StartWith("--annotate-elements cannot be combined with --capture-mode window"));
        }

        private static ScreenshotSchema DeserializeScreenshotSchema(JObject parameters)
        {
            ScreenshotSchema? schema = parameters.ToObject<ScreenshotSchema>(
                UnityCliLoopToolParameterSerializer.CamelCaseSerializer);
            Assert.That(schema, Is.Not.Null);
            return schema!;
        }

        private static async Task<UnityCliLoopToolResponse> ExecuteScreenshot(JObject parameters)
        {
            ScreenshotTool tool = new();
            return await tool.ExecuteAsync(parameters, CancellationToken.None);
        }

        private static async Task<string> ReadValidationMessageAsync<T>(Task<T> capture)
        {
            // Why not Assert.ThrowsAsync: it blocks the main thread synchronously in this NUnit version.
            try
            {
                await UncanceledAwaits.AwaitValueAsync(capture);
            }
            catch (UnityCliLoopToolParameterValidationException exception)
            {
                return exception.Message;
            }

            Assert.Fail("Expected UnityCliLoopToolParameterValidationException.");
            return "";
        }

        private sealed class PlayingStateReader : IScreenshotEditorStateReader
        {
            public bool IsPlaying => true;
            public bool IsPaused => false;
            public bool IsBatchMode => false;
            public bool HasPlayModeView => true;
        }
    }
}
