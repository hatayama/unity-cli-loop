using System.Collections.Generic;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.Infrastructure;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Pins which screenshot response fields appear on the wire so deleting a ShouldSerialize method cannot go unnoticed.
    /// </summary>
    public sealed class ScreenshotResponseWarningContractTests
    {
        /// <summary>
        /// What: an empty Warning is omitted from production JSON so `"Warning":""` cannot reappear unnoticed.
        /// </summary>
        [Test]
        public void ScreenshotResponse_WhenWarningIsEmpty_OmitsWarningPropertyFromJson()
        {
            ScreenshotResponse response = new ScreenshotResponse();

            string json = JsonConvert.SerializeObject(
                response,
                Formatting.None,
                JsonRpcResponseSerializer.Settings);
            JObject parsed = JObject.Parse(json);

            Assert.That(json, Does.Not.Contain("\"Warning\""));
            Assert.That(parsed.Property("Warning"), Is.Null);
        }

        /// <summary>
        /// What: a set Warning serializes under Warning with the exact chrome-warning sentence.
        /// </summary>
        [Test]
        public void ScreenshotResponse_WhenWarningIsSet_SerializesExactChromeWarningSentence()
        {
            ScreenshotResponse response = new ScreenshotResponse
            {
                Warning =
                    "This window capture includes Unity Editor chrome. If you wanted the Game View image (typical during Play Mode), re-run with --capture-mode rendering."
            };

            string json = JsonConvert.SerializeObject(
                response,
                Formatting.None,
                JsonRpcResponseSerializer.Settings);
            JObject parsed = JObject.Parse(json);

            Assert.That(
                json,
                Does.Contain(
                    "\"Warning\":\"This window capture includes Unity Editor chrome. If you wanted the Game View image (typical during Play Mode), re-run with --capture-mode rendering.\""));
            Assert.That(
                parsed.Value<string>("Warning"),
                Is.EqualTo(
                    "This window capture includes Unity Editor chrome. If you wanted the Game View image (typical during Play Mode), re-run with --capture-mode rendering."));
        }

        /// <summary>
        /// What: ResolvedCaptureMode is always present on the wire as window or rendering.
        /// </summary>
        [Test]
        public void ScreenshotResponse_WhenResolvedCaptureModeIsSet_SerializesExactWireName()
        {
            ScreenshotResponse response = new ScreenshotResponse
            {
                ResolvedCaptureMode = "rendering"
            };

            string json = JsonConvert.SerializeObject(
                response,
                Formatting.None,
                JsonRpcResponseSerializer.Settings);
            JObject parsed = JObject.Parse(json);

            Assert.That(parsed.Value<string>("ResolvedCaptureMode"), Is.EqualTo("rendering"));
        }
    

        /// <summary>
        /// What: a rendering capture's constant formulas are left out of the JSON.
        /// </summary>
        [Test]
        public void ScreenshotInfo_WithRenderingFormulas_OmitsBothFormulaProperties()
        {
            ScreenshotInfo info = new ScreenshotInfo
            {
                ScreenshotToInputFormula = UnityCliLoopConstants.SCREENSHOT_RENDERING_TO_INPUT_FORMULA,
                UnityInputFormula = UnityCliLoopConstants.COORDINATE_CONVERSION_FORMULA_GAME_VIEW_INPUT_TO_UNITY
            };

            JObject parsed = Serialize(info);

            Assert.That(parsed.Property("ScreenshotToInputFormula"), Is.Null);
            Assert.That(parsed.Property("UnityInputFormula"), Is.Null);
        }

        /// <summary>
        /// What: a window capture keeps its warning that its pixels cannot be used as input.
        /// </summary>
        [Test]
        public void ScreenshotInfo_WithWindowWarning_KeepsScreenshotToInputFormula()
        {
            ScreenshotInfo info = new ScreenshotInfo
            {
                ScreenshotToInputFormula = UnityCliLoopConstants.SCREENSHOT_WINDOW_TO_INPUT_FORMULA_UNAVAILABLE,
                UnityInputFormula = ""
            };

            JObject parsed = Serialize(info);

            Assert.That(
                parsed.Value<string>("ScreenshotToInputFormula"),
                Is.EqualTo(UnityCliLoopConstants.SCREENSHOT_WINDOW_TO_INPUT_FORMULA_UNAVAILABLE));
            Assert.That(parsed.Property("UnityInputFormula"), Is.Null);
        }

        /// <summary>
        /// What: empty annotation and raycast lists are left out of the JSON.
        /// </summary>
        [Test]
        public void ScreenshotInfo_WithEmptyAnnotationLists_OmitsThem()
        {
            JObject parsed = Serialize(new ScreenshotInfo());

            Assert.That(parsed.Property("AnnotatedElements"), Is.Null);
            Assert.That(parsed.Property("RaycastLayerSummaries"), Is.Null);
            Assert.That(parsed.Property("RaycastLayerNamesChecked"), Is.Null);
        }

        /// <summary>
        /// What: each annotation or raycast list with one entry appears in the JSON.
        /// </summary>
        [Test]
        public void ScreenshotInfo_WithOneEntryInEachList_SerializesThem()
        {
            ScreenshotInfo info = new ScreenshotInfo
            {
                AnnotatedElements = new List<UIElementInfo> { new UIElementInfo { Name = "Button" } },
                RaycastLayerSummaries = new List<RaycastLayerSummaryInfo> { new RaycastLayerSummaryInfo { Layer = "Default" } },
                RaycastLayerNamesChecked = new List<string> { "Default" }
            };

            JObject parsed = Serialize(info);

            Assert.That(parsed["AnnotatedElements"], Has.Count.EqualTo(1));
            Assert.That(parsed["RaycastLayerSummaries"], Has.Count.EqualTo(1));
            Assert.That(parsed["RaycastLayerNamesChecked"], Has.Count.EqualTo(1));
        }

        /// <summary>
        /// What: TimedOut false, an empty Message, and empty NextActions are left out of the JSON.
        /// </summary>
        [Test]
        public void ScreenshotResponse_WithDefaultStatusFields_OmitsThem()
        {
            JObject parsed = Serialize(new ScreenshotResponse());

            Assert.That(parsed.Property("TimedOut"), Is.Null);
            Assert.That(parsed.Property("Message"), Is.Null);
            Assert.That(parsed.Property("NextActions"), Is.Null);
        }

        /// <summary>
        /// What: a timed-out capture reports TimedOut true.
        /// </summary>
        [Test]
        public void ScreenshotResponse_WhenTimedOut_SerializesTimedOutTrue()
        {
            JObject parsed = Serialize(new ScreenshotResponse { TimedOut = true });

            Assert.That(parsed.Value<bool>("TimedOut"), Is.True);
        }

        /// <summary>
        /// What: a non-empty Message appears in the JSON with the same text.
        /// </summary>
        [Test]
        public void ScreenshotResponse_WhenMessageIsSet_SerializesMessage()
        {
            JObject parsed = Serialize(new ScreenshotResponse { Message = "Capture failed." });

            Assert.That(parsed.Value<string>("Message"), Is.EqualTo("Capture failed."));
        }

        /// <summary>
        /// What: NextActions with one entry appears in the JSON with that entry.
        /// </summary>
        [Test]
        public void ScreenshotResponse_WhenNextActionsHasOneEntry_SerializesNextActions()
        {
            JObject parsed = Serialize(new ScreenshotResponse { NextActions = new[] { "Enter Play Mode first." } });

            Assert.That(parsed["NextActions"], Has.Count.EqualTo(1));
            Assert.That(parsed["NextActions"][0].Value<string>(), Is.EqualTo("Enter Play Mode first."));
        }

        /// <summary>
        /// What: Success, ScreenshotCount, and ResolvedCaptureMode are always in the JSON.
        /// </summary>
        [Test]
        public void ScreenshotResponse_WithDefaults_KeepsAlwaysPresentFields()
        {
            JObject parsed = Serialize(new ScreenshotResponse());

            Assert.That(parsed.Property("Success"), Is.Not.Null);
            Assert.That(parsed.Property("ScreenshotCount"), Is.Not.Null);
            Assert.That(parsed.Property("ResolvedCaptureMode"), Is.Not.Null);
        }

        private static JObject Serialize(object value)
        {
            string json = JsonConvert.SerializeObject(
                value,
                Formatting.None,
                JsonRpcResponseSerializer.Settings);
            return JObject.Parse(json);
        }
    }
}
