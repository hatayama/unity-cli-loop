using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.Infrastructure;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies how a rendering screenshot reports the game moment its image was read at.
    /// </summary>
    public sealed class ScreenshotCaptureMomentTests
    {
        /// <summary>
        /// Verifies a screenshot without a known moment, such as a window capture, leaves both moment fields
        /// off the wire.
        /// </summary>
        [Test]
        public void ScreenshotInfo_WithoutAMoment_OmitsTheMomentFields()
        {
            JObject parsed = Serialize(new ScreenshotInfo());

            Assert.That(parsed.Property("CapturedAtGameTime"), Is.Null);
            Assert.That(parsed.Property("CapturedAtFrame"), Is.Null);
        }

        /// <summary>
        /// Verifies known start and read moments serialize the start time, the read time, and the read frame.
        /// </summary>
        [Test]
        public void ApplyCaptureMoment_WithKnownMoments_SerializesStartAndReadMoments()
        {
            ScreenshotInfo info = new ScreenshotInfo();

            ScreenshotCaptureResults.ApplyCaptureMoment(info, new GameCaptureMoment(1.0f, 800), new GameCaptureMoment(1.25f, 812));

            JObject parsed = Serialize(info);
            Assert.That(parsed.Value<float>("RequestedAtGameTime"), Is.EqualTo(1.0f));
            Assert.That(parsed.Value<float>("CapturedAtGameTime"), Is.EqualTo(1.25f));
            Assert.That(parsed.Value<int>("CapturedAtFrame"), Is.EqualTo(812));
        }

        /// <summary>
        /// Verifies an unknown moment, as left by a capture that never read an image, adds nothing.
        /// </summary>
        [Test]
        public void ApplyCaptureMoment_WithAnUnknownMoment_LeavesTheFieldsOff()
        {
            ScreenshotInfo info = new ScreenshotInfo();

            ScreenshotCaptureResults.ApplyCaptureMoment(info, new GameCaptureMoment(1.0f, 800), default);

            JObject parsed = Serialize(info);
            Assert.That(parsed.Property("CapturedAtFrame"), Is.Null);
            Assert.That(parsed.Property("RequestedAtGameTime"), Is.Null);
        }

        /// <summary>
        /// Verifies recording a moment on rendering image info keeps the sizes and offset it already held.
        /// </summary>
        [Test]
        public void WithCaptureMoment_KeepsTheImageGeometry()
        {
            GameRenderingImageInfo geometry = new GameRenderingImageInfo(new Vector2(1280, 720), new Vector2(1280, 700), 20);

            GameRenderingImageInfo stamped = geometry.WithCaptureMoment(new GameCaptureMoment(3f, 90));

            Assert.That(stamped.GameViewSize, Is.EqualTo(new Vector2(1280, 720)));
            Assert.That(stamped.RenderingImageSize, Is.EqualTo(new Vector2(1280, 700)));
            Assert.That(stamped.ImageToInputOffsetY, Is.EqualTo(20));
            Assert.That(stamped.CaptureMoment.FrameCount, Is.EqualTo(90));
        }

        private static JObject Serialize(ScreenshotInfo info)
        {
            return JObject.Parse(JsonConvert.SerializeObject(info, Formatting.None, JsonRpcResponseSerializer.Settings));
        }
    }
}
