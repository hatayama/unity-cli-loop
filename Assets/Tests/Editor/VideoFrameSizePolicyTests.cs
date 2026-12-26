using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies H.264-safe even-dimension rounding for video frames.
    /// </summary>
    public sealed class VideoFrameSizePolicyTests
    {
        /// <summary>
        /// What: an odd size is rounded down to the previous even value.
        /// </summary>
        [Test]
        public void RoundDownToEven_WhenOdd_ReturnsPreviousEven()
        {
            int rounded = VideoFrameSizePolicy.RoundDownToEven(723);

            Assert.That(rounded, Is.EqualTo(722));
        }

        /// <summary>
        /// What: an even size is left unchanged.
        /// </summary>
        [Test]
        public void RoundDownToEven_WhenEven_ReturnsSameValue()
        {
            int rounded = VideoFrameSizePolicy.RoundDownToEven(1286);

            Assert.That(rounded, Is.EqualTo(1286));
        }

        /// <summary>
        /// What: size 1 rounds to 0 so Start can reject an unusable encoder size.
        /// </summary>
        [Test]
        public void RoundDownToEven_WhenOne_ReturnsZero()
        {
            int rounded = VideoFrameSizePolicy.RoundDownToEven(1);

            Assert.That(rounded, Is.EqualTo(0));
        }

        /// <summary>
        /// What: scale 1.0 rounds an odd side up, so the encoder holds every source pixel unscaled plus one padding line.
        /// </summary>
        [Test]
        public void Resolve_WhenScaleIsOne_RoundsOddSidesUpToKeepEveryPixel()
        {
            (int width, int height) size = VideoFrameSizePolicy.Resolve(1285, 723, 1.0f);

            Assert.That(size.width, Is.EqualTo(1286));
            Assert.That(size.height, Is.EqualTo(724));
        }

        /// <summary>
        /// What: scale 1.0 leaves an even source size as it is.
        /// </summary>
        [Test]
        public void Resolve_WhenScaleIsOneAndSidesAreEven_KeepsTheSourceSize()
        {
            (int width, int height) size = VideoFrameSizePolicy.Resolve(1280, 720, 1.0f);

            Assert.That(size.width, Is.EqualTo(1280));
            Assert.That(size.height, Is.EqualTo(720));
        }

        /// <summary>
        /// What: a padded recording names the source size and where the black line went; an unpadded or scaled
        /// one has no note.
        /// </summary>
        [Test]
        public void DescribePadding_NamesTheSourceSizeOnlyWhenPadded()
        {
            Assert.That(
                VideoFrameSizePolicy.DescribePadding(1285, 723, 1286, 724),
                Is.EqualTo("The source is 1285x723, so one black column on the right and one black row at the bottom were added; the image itself is not scaled."));
            Assert.That(
                VideoFrameSizePolicy.DescribePadding(1280, 723, 1280, 724),
                Is.EqualTo("The source is 1280x723, so one black row at the bottom was added; the image itself is not scaled."));
            Assert.That(VideoFrameSizePolicy.DescribePadding(1280, 720, 1280, 720), Is.Null);
            Assert.That(VideoFrameSizePolicy.DescribePadding(1286, 723, 642, 360), Is.Null);
        }

        /// <summary>
        /// What: a capture size at least the source size is read unscaled and padded; a smaller one is scaled.
        /// </summary>
        [Test]
        public void IsUnscaledCopy_TellsPaddedFromScaledCaptures()
        {
            Assert.That(VideoFrameSizePolicy.IsUnscaledCopy(1285, 723, 1286, 724), Is.True);
            Assert.That(VideoFrameSizePolicy.IsUnscaledCopy(1280, 720, 1280, 720), Is.True);
            Assert.That(VideoFrameSizePolicy.IsUnscaledCopy(1286, 723, 642, 360), Is.False);
        }

        /// <summary>
        /// What: scale 0.5 floors then even-rounds (1286×723 → 642×360).
        /// </summary>
        [Test]
        public void Resolve_WhenScaleIsHalf_FloorsThenEvenRounds()
        {
            (int width, int height) size = VideoFrameSizePolicy.Resolve(1286, 723, 0.5f);

            Assert.That(size.width, Is.EqualTo(642));
            Assert.That(size.height, Is.EqualTo(360));
        }

        /// <summary>
        /// What: scale 0.25 floors then even-rounds (1286×723 → 320×180).
        /// </summary>
        [Test]
        public void Resolve_WhenScaleIsQuarter_FloorsThenEvenRounds()
        {
            (int width, int height) size = VideoFrameSizePolicy.Resolve(1286, 723, 0.25f);

            Assert.That(size.width, Is.EqualTo(320));
            Assert.That(size.height, Is.EqualTo(180));
        }

        /// <summary>
        /// What: scale 0.1 floors then even-rounds (1286×723 → 128×72).
        /// </summary>
        [Test]
        public void Resolve_WhenScaleIsOneTenth_FloorsThenEvenRounds()
        {
            (int width, int height) size = VideoFrameSizePolicy.Resolve(1286, 723, 0.1f);

            Assert.That(size.width, Is.EqualTo(128));
            Assert.That(size.height, Is.EqualTo(72));
        }

        /// <summary>
        /// What: scale 0.9 of 1280×720 floors to 1152×648 instead of the 1150 that double rounding produces.
        /// </summary>
        [Test]
        public void Resolve_WhenScaleIsNineTenthsOf1280x720_Returns1152x648()
        {
            (int width, int height) size = VideoFrameSizePolicy.Resolve(1280, 720, 0.9f);

            Assert.That(size.width, Is.EqualTo(1152));
            Assert.That(size.height, Is.EqualTo(648));
        }

        /// <summary>
        /// What: scale 0.125972 of 1286×723 floors to 160×90, not the 162 that single-precision rounding produces.
        /// </summary>
        [Test]
        public void Resolve_WhenFloatProductRoundsUpAcrossInteger_FloorsToEven160x90()
        {
            (int width, int height) size = VideoFrameSizePolicy.Resolve(1286, 723, 0.125972f);

            Assert.That(size.width, Is.EqualTo(160));
            Assert.That(size.height, Is.EqualTo(90));
        }

        /// <summary>
        /// What: a source that shrinks below 2px even-rounds to 0 so Start can reject it.
        /// </summary>
        [Test]
        public void Resolve_WhenScaleShrinksBelowTwoPixels_ReturnsZeroWidth()
        {
            (int width, int height) size = VideoFrameSizePolicy.Resolve(3, 8, 0.25f);

            Assert.That(size.width, Is.EqualTo(0));
            Assert.That(size.height, Is.EqualTo(2));
        }

        /// <summary>
        /// What: scale 0.5 of 1286×723 matches a 642×360 encoder after Resolve.
        /// </summary>
        [Test]
        public void MatchesCaptureSize_WhenHalfOf1286x723_Matches642x360()
        {
            bool matches = VideoFrameSizePolicy.MatchesCaptureSize(
                1286,
                723,
                0.5f,
                642,
                360);

            Assert.That(matches, Is.True);
        }

        /// <summary>
        /// What: a resized Game View fails the 0.5 match against the original encoder size.
        /// </summary>
        [Test]
        public void MatchesCaptureSize_WhenSourceResized_DoesNotMatchOriginalEncoder()
        {
            bool matches = VideoFrameSizePolicy.MatchesCaptureSize(
                1288,
                724,
                0.5f,
                642,
                360);

            Assert.That(matches, Is.False);
        }

        /// <summary>
        /// What: a 3px-narrower Game View at 0.5 does not match the original encoder size.
        /// </summary>
        [Test]
        public void MatchesCaptureSize_WhenSourceShrinksByThreePixelsAtHalf_DoesNotMatch()
        {
            bool matches = VideoFrameSizePolicy.MatchesCaptureSize(
                1283,
                723,
                0.5f,
                642,
                360);

            Assert.That(matches, Is.False);
        }
    }
}
