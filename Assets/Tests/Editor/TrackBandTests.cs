using NUnit.Framework;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the size, cell text and pixels of the value band drawn below the game image.
    /// </summary>
    public sealed class TrackBandTests
    {
        private static TrackBandLayout Layout(int width, params string[] labels)
        {
            TrackBandLayoutResult result = TrackBandLayout.Create(width, labels);
            Assert.That(result.Error, Is.Null);
            return result.Layout;
        }

        /// <summary>
        /// What: a 640-wide recording uses scale 1 and two columns; eight tracks take four rows plus the time line.
        /// </summary>
        [Test]
        public void Create_640WideEightTracks_TwoColumnsFourRows()
        {
            TrackBandLayout layout = Layout(640, "a", "b", "c", "d", "e", "f", "g", "h");

            Assert.That(layout.Scale, Is.EqualTo(1));
            Assert.That(layout.Columns, Is.EqualTo(2));
            Assert.That(layout.Rows, Is.EqualTo(4));
            Assert.That(layout.Height, Is.EqualTo(TrackBandLayout.LineHeightUnits * 5 + TrackBandLayout.PaddingUnits * 2));
        }

        /// <summary>
        /// What: the band height is always even, as H.264 requires, and grows with the width-based scale.
        /// </summary>
        [TestCase(640, 1)]
        [TestCase(1280, 1)]
        [TestCase(1920, 3)]
        [TestCase(1281, 3)]
        public void Create_Height_IsEvenAndScaled(int width, int trackCount)
        {
            string[] labels = new string[trackCount];
            for (int i = 0; i < trackCount; i++)
            {
                labels[i] = "t" + i;
            }

            TrackBandLayout layout = Layout(width, labels);

            Assert.That(layout.Height % 2, Is.EqualTo(0));
            Assert.That(layout.Scale, Is.EqualTo(Mathf.Max(1, width / 640)));
        }

        /// <summary>
        /// What: a narrow recording falls back to one column, and one too narrow for any readable cell is refused.
        /// </summary>
        [Test]
        public void Create_NarrowWidths_OneColumnOrRefused()
        {
            Assert.That(Layout(160, "a", "b").Columns, Is.EqualTo(1));

            TrackBandLayoutResult tooNarrow = TrackBandLayout.Create(60, new[] { "a" });

            Assert.That(tooNarrow.Layout, Is.Null);
            Assert.That(tooNarrow.Error, Does.Contain("narrow"));
        }

        /// <summary>
        /// What: a long label is shortened from the left so the value stays fully visible.
        /// </summary>
        [Test]
        public void FormatCell_LongLabel_KeepsValueAndLabelEnd()
        {
            TrackBandLayout layout = Layout(160, "Player.Rigidbody2D.velocity.y");

            string cell = layout.FormatCell(0, "-12.500");

            Assert.That(cell.Length, Is.LessThanOrEqualTo(layout.CellGlyphs));
            Assert.That(cell, Does.EndWith("velocity.y=-12.500"));
            Assert.That(cell, Does.StartWith(".."));
        }

        /// <summary>
        /// What: a value longer than its reserved room is cut at the end and still leaves room for the label.
        /// </summary>
        [Test]
        public void FormatCell_LongValue_IsCutWithDots()
        {
            TrackBandLayout layout = Layout(640, "Enemy.state");

            string cell = layout.FormatCell(0, new string('x', 40));

            Assert.That(cell, Does.StartWith("Enemy.state="));
            Assert.That(cell, Does.EndWith("..."));
            Assert.That(cell.Length - "Enemy.state=".Length, Is.EqualTo(TrackBandLayout.MaxValueGlyphs));
        }

        /// <summary>
        /// What: slot values are shown with invariant formatting, three decimals for floats, and a word for each issue.
        /// </summary>
        [Test]
        public void FormatValue_EachKind_IsReadable()
        {
            Assert.That(TrackBandText.FormatValue(RecordingTrackSlot.WithValue(1.5f)), Is.EqualTo("1.500"));
            Assert.That(TrackBandText.FormatValue(RecordingTrackSlot.WithValue(42L)), Is.EqualTo("42"));
            Assert.That(TrackBandText.FormatValue(RecordingTrackSlot.WithValue(true)), Is.EqualTo("true"));
            Assert.That(TrackBandText.FormatValue(RecordingTrackSlot.WithValue(double.NaN)), Is.EqualTo("NaN"));
            Assert.That(TrackBandText.FormatValue(RecordingTrackSlot.WithValue("Chase")), Is.EqualTo("Chase"));
            Assert.That(TrackBandText.FormatValue(RecordingTrackSlot.WithIssue(RecordingTrackSlotState.Missing)), Is.EqualTo("-"));
            Assert.That(TrackBandText.FormatValue(RecordingTrackSlot.WithError("x")), Is.EqualTo("error"));
        }

        /// <summary>
        /// What: the time line uses two decimals and the capture index.
        /// </summary>
        [Test]
        public void FormatHeader_UsesSecondsAndCaptureIndex()
        {
            Assert.That(TrackBandText.FormatHeader(1.234, 37), Is.EqualTo("t=1.23s  capture=37"));
        }

        /// <summary>
        /// What: rendering clears the whole band opaque, so digits from the previous frame never remain.
        /// </summary>
        [Test]
        public void Render_ClearsEveryBandPixelOpaque()
        {
            TrackBandLayout layout = Layout(160, "a");
            Color32[] band = new Color32[160 * layout.Height];
            for (int i = 0; i < band.Length; i++)
            {
                band[i] = new Color32(255, 0, 0, 0);
            }

            TrackBandRenderer.Render(layout, band, "t=0.00s  capture=0", new[] { "a=1" });

            foreach (Color32 pixel in band)
            {
                Assert.That(pixel.a, Is.EqualTo(255));
                Assert.That(pixel.r == 255 && pixel.g == 0, Is.False);
            }
        }

        /// <summary>
        /// What: text is drawn top-down in Unity's bottom-up rows: the first text line lands near the top of the band.
        /// </summary>
        [Test]
        public void Render_FirstLineIsNearTheTopOfTheBand()
        {
            TrackBandLayout layout = Layout(160, "a");
            Color32[] band = new Color32[160 * layout.Height];

            TrackBandRenderer.Render(layout, band, "|", new string[] { "" });

            int padding = TrackBandLayout.PaddingUnits;
            int topTextRow = layout.Height - 1 - padding;
            int column = padding + 2;
            Assert.That(band[topTextRow * 160 + column], Is.EqualTo(TrackBandRenderer.HeaderColor));
            Assert.That(band[padding * 160 + column], Is.EqualTo(TrackBandRenderer.BackgroundColor));
        }

        /// <summary>
        /// What: characters outside printable ASCII are drawn as '?' instead of being skipped or crashing.
        /// </summary>
        [Test]
        public void Render_NonAscii_DrawsQuestionMark()
        {
            TrackBandLayout layout = Layout(160, "a");
            Color32[] japanese = new Color32[160 * layout.Height];
            Color32[] question = new Color32[160 * layout.Height];

            TrackBandRenderer.Render(layout, japanese, "あ", new[] { "\n" });
            TrackBandRenderer.Render(layout, question, "?", new[] { "?" });

            Assert.That(japanese, Is.EqualTo(question));
        }
    }
}
