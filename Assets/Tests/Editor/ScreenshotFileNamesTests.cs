using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies how a screenshot names its files: the timestamped default, a caller-chosen name with a
    /// number per matched window, and the names a caller may not choose.
    /// </summary>
    public sealed class ScreenshotFileNamesTests
    {
        private const string Timestamp = "20261226_101500_123";

        /// <summary>
        /// Verifies that without a chosen name one image keeps the stem and timestamp, and several images
        /// are numbered from 1 before the timestamp.
        /// </summary>
        [Test]
        public void Build_WithoutAName_KeepsTheTimestampedDefault()
        {
            Assert.That(ScreenshotFileNames.Build("", "Game", Timestamp, 0, 1), Is.EqualTo("Game_20261226_101500_123.png"));
            Assert.That(ScreenshotFileNames.Build("", "Inspector", Timestamp, 1, 2), Is.EqualTo("Inspector_2_20261226_101500_123.png"));
        }

        /// <summary>
        /// Verifies a chosen name replaces stem and timestamp, so the same name gives the same path on every run,
        /// and several images get _1, _2 after it.
        /// </summary>
        [Test]
        public void Build_WithAName_UsesItWithoutTimestamp()
        {
            Assert.That(ScreenshotFileNames.Build("before-fix", "Rendering", Timestamp, 0, 1), Is.EqualTo("before-fix.png"));
            Assert.That(ScreenshotFileNames.Build("before-fix", "Inspector", Timestamp, 0, 2), Is.EqualTo("before-fix_1.png"));
            Assert.That(ScreenshotFileNames.Build("before-fix", "Inspector", Timestamp, 1, 2), Is.EqualTo("before-fix_2.png"));
        }

        /// <summary>
        /// Verifies a name that already ends in .png, in any letter case, does not end up as .png.png.
        /// </summary>
        [Test]
        public void Build_WithANameEndingInPng_DoesNotDoubleTheExtension()
        {
            Assert.That(ScreenshotFileNames.Build("after.png", "Rendering", Timestamp, 0, 1), Is.EqualTo("after.png"));
            Assert.That(ScreenshotFileNames.Build("after.PNG", "Rendering", Timestamp, 0, 1), Is.EqualTo("after.png"));
        }

        /// <summary>
        /// Verifies plain names, including dots, dashes, spaces inside, and non-ASCII letters, are accepted.
        /// </summary>
        [TestCase("before")]
        [TestCase("1280x720 after.v2")]
        [TestCase("修正前")]
        public void FindProblem_WithAPlainName_ReturnsNull(string name)
        {
            Assert.That(ScreenshotFileNames.FindProblem(name), Is.Null);
        }

        /// <summary>
        /// Verifies names that would leave the output directory, cannot be a file on Windows, or name no file are
        /// refused with a reason.
        /// </summary>
        [TestCase("sub/shot")]
        [TestCase("sub\\shot")]
        [TestCase("a:b")]
        [TestCase("a*b")]
        [TestCase("a\tb")]
        [TestCase("..")]
        [TestCase(".")]
        [TestCase("   ")]
        [TestCase("shot.")]
        [TestCase("shot ")]
        [TestCase(".png")]
        public void FindProblem_WithAnUnusableName_ReturnsAReason(string name)
        {
            Assert.That(ScreenshotFileNames.FindProblem(name), Is.Not.Null.And.Not.Empty);
        }
    }
}
