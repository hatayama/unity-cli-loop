using System.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies that an answer without a picture says which cameras there are and how to name one of them.
    /// </summary>
    public sealed class SceneCameraAnswersTests
    {
        /// <summary>
        /// Verifies several matches are told apart by a value to copy and by whether they are off. The scene stays away while
        /// all cameras are in the same one, because it tells nothing apart then.
        /// </summary>
        [Test]
        public void CreateNotChosen_WithSeveralMatches_TellsThemApart()
        {
            SceneCameraEntry[] cameras =
            {
                new("HudCamera", "A/HudCamera", "Battle", false),
                new("HudCamera", "B/HudCamera", "Battle", true),
                new("Main Camera", "Main Camera", "Battle", false)
            };

            ScreenshotResponse response = CreateAnswers(cameras).CreateNotChosen("HudCamera", new[] { 0, 1 }, false);

            Assert.That(response.Success, Is.False);
            Assert.That(
                response.Message,
                Is.EqualTo("2 cameras match 'HudCamera', so none was captured: \"A/HudCamera\", \"B/HudCamera\" (off)."));
            Assert.That(response.NextActions, Is.EqualTo(new[] { "Retry with --camera and one of the quoted values in Message." }));
        }

        /// <summary>
        /// Verifies cameras with the same path in two scenes get numbers and the names of their scenes, and that a scene
        /// without a name is called unsaved.
        /// </summary>
        [Test]
        public void CreateNotChosen_WithTheSamePathInTwoScenes_NumbersThem()
        {
            SceneCameraEntry[] cameras =
            {
                new("Main Camera", "Main Camera", "Battle", false),
                new("Main Camera", "Main Camera", "", true)
            };

            ScreenshotResponse response = CreateAnswers(cameras).CreateNotChosen("Main Camera", new[] { 0, 1 }, true);

            Assert.That(response.Message, Does.Contain("\"Main Camera#1\" (scene Battle), \"Main Camera#2\" (unsaved scene, off)"));
        }

        /// <summary>
        /// Verifies a value of no camera lists every camera, those that contain the value in another letter case first,
        /// wherever in the path it is.
        /// </summary>
        [TestCase("minimap", "\"Rig/MinimapCamera\", \"Main Camera\", \"HudCamera\"")]
        [TestCase("rig", "\"Rig/MinimapCamera\", \"Main Camera\", \"HudCamera\"")]
        public void CreateNotChosen_WithoutAMatch_ListsTheLikelyCamerasFirst(string value, string expected)
        {
            SceneCameraEntry[] cameras =
            {
                new("Main Camera", "Main Camera", "Battle", false),
                new("MinimapCamera", "Rig/MinimapCamera", "Battle", false),
                new("HudCamera", "HudCamera", "Battle", false)
            };

            ScreenshotResponse response = CreateAnswers(cameras).CreateNotChosen(value, new int[0], true);

            Assert.That(response.Success, Is.False);
            Assert.That(
                response.Message,
                Is.EqualTo($"No loaded camera has the name or path '{value}'. The cameras are {expected}."));
        }

        /// <summary>
        /// Verifies a camera that is not found outside Play Mode points to Play Mode, where scripts create cameras, and that
        /// this hint stays away in Play Mode.
        /// </summary>
        [TestCase(false, true)]
        [TestCase(true, false)]
        public void CreateNotChosen_WithoutAMatch_PointsToPlayModeOnlyOutsideIt(bool isPlaying, bool expected)
        {
            SceneCameraEntry[] cameras = { new("Main Camera", "Main Camera", "Battle", false) };

            ScreenshotResponse response = CreateAnswers(cameras).CreateNotChosen("Boss", new int[0], isPlaying);

            Assert.That(response.NextActions.Any(action => action.Contains("control-play-mode --action Play")), Is.EqualTo(expected));
        }

        /// <summary>
        /// Verifies scenes without any camera get their own answer, which offers no value to retry with.
        /// </summary>
        [Test]
        public void CreateNotChosen_WithoutAnyCamera_SaysSo()
        {
            ScreenshotResponse response = CreateAnswers().CreateNotChosen("Main Camera", new int[0], true);

            Assert.That(response.Success, Is.False);
            Assert.That(response.Message, Is.EqualTo("The loaded scenes have no camera."));
            Assert.That(response.NextActions, Is.Empty);
        }

        /// <summary>
        /// Verifies a long list is cut, says how many are left, and names the command that shows all of them.
        /// </summary>
        [TestCase(20, false, ", \"Eye20\".")]
        [TestCase(21, true, ", \"Eye20\", and 1 more.")]
        public void CreateNotChosen_WithManyCameras_CutsTheList(int count, bool isCut, string expectedEnd)
        {
            SceneCameraEntry[] cameras = Enumerable.Range(1, count)
                .Select(number => new SceneCameraEntry("Eye" + number, "Eye" + number, "Battle", false))
                .ToArray();

            ScreenshotResponse response = CreateAnswers(cameras).CreateNotChosen("Boss", new int[0], true);

            Assert.That(response.Message, Does.EndWith(expectedEnd));
            Assert.That(response.NextActions.Any(action => action.Contains("find-game-objects")), Is.EqualTo(isCut));
        }

        /// <summary>
        /// Verifies the command for a cut list of matches asks for every camera there is, because it finds those that do not
        /// match too.
        /// </summary>
        [Test]
        public void CreateNotChosen_WithManyMatches_AsksForAllCameras()
        {
            SceneCameraEntry[] cameras = Enumerable.Range(1, 26)
                .Select(number => new SceneCameraEntry(number <= 21 ? "Eye" : "Other", $"Rig{number}/Eye", "Battle", false))
                .ToArray();

            ScreenshotResponse response = CreateAnswers(cameras).CreateNotChosen("Eye", Enumerable.Range(0, 21).ToArray(), true);

            Assert.That(response.Message, Does.Contain("and 1 more"));
            Assert.That(
                response.NextActions.Any(action => action.Contains("`uloop find-game-objects --required-components Camera --include-inactive --max-count 26`")),
                Is.True);
        }

        /// <summary>
        /// Verifies an Overlay camera points to the Base cameras that show it, or says that none does.
        /// </summary>
        [Test]
        public void CreateOnlyOnTopOfOthers_NamesTheBaseCamerasThatShowIt()
        {
            SceneCameraEntry[] cameras =
            {
                new("Main Camera", "Main Camera", "Battle", false),
                new("UICamera", "UICamera", "Battle", false)
            };
            SceneCameraAnswers answers = CreateAnswers(cameras);

            ScreenshotResponse shown = answers.CreateOnlyOnTopOfOthers(1, new[] { 0 });
            ScreenshotResponse notShown = answers.CreateOnlyOnTopOfOthers(1, new int[0]);

            Assert.That(shown.Success, Is.False);
            Assert.That(shown.Message, Does.Contain("Camera \"UICamera\" is a URP Overlay camera"));
            Assert.That(shown.Message, Does.Contain("It is part of the picture of \"Main Camera\"."));
            Assert.That(notShown.Success, Is.False);
            Assert.That(notShown.Message, Does.Contain("No Base camera has it in its stack"));
        }

        /// <summary>
        /// Verifies a finished capture names its camera and says what the picture does not tell: that the camera is off, or
        /// that other cameras are left out.
        /// </summary>
        [TestCase(false, false, "Captured camera \"Main Camera\".")]
        [TestCase(true, false, "Captured camera \"Main Camera\" (off). The game does not show this picture now.")]
        [TestCase(false, true, "Captured camera \"Main Camera\". The game draws it over other cameras, which are left out here; black is where it draws nothing.")]
        public void DescribeCapture_SaysWhatThePictureDoesNotTell(bool isOff, bool drawsOverOthers, string expected)
        {
            SceneCameraEntry[] cameras = { new("Main Camera", "Main Camera", "Battle", isOff) };

            Assert.That(CreateAnswers(cameras).DescribeCapture(0, drawsOverOthers), Is.EqualTo(expected));
        }

        private static SceneCameraAnswers CreateAnswers(params SceneCameraEntry[] cameras)
        {
            return new SceneCameraAnswers(cameras, new SceneCameraSelector(cameras));
        }
    }
}
