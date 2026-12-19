using System.Collections.Generic;
using Newtonsoft.Json;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the per-track summary, the per-frame wire values, and the labels shown for each track.
    /// </summary>
    public sealed class RecordingTrackSeriesTests
    {
        private static RecordingTrackSpec Spec(string text)
        {
            RecordingTrackSpecParseResult parsed = RecordingTrackSpecParser.Parse(text);
            Assert.That(parsed.Error, Is.Null);
            return parsed.Spec;
        }

        private static RecordingTrackSeries NumberSeries()
        {
            return new RecordingTrackSeries(
                new[] { Spec("Player:Body.speed") },
                new[] { RecordingTrackValueKind.Number },
                new[] { "Player.speed" });
        }

        private static RecordingTrackSlot[] One(RecordingTrackSlot slot)
        {
            return new[] { slot };
        }

        /// <summary>
        /// What: first, last, min and max come from slots with values, and the earliest frame wins a tie.
        /// </summary>
        [Test]
        public void Summarize_Numbers_TracksExtremesAndEarliestTie()
        {
            RecordingTrackSeries series = NumberSeries();
            series.Add(One(RecordingTrackSlot.WithIssue(RecordingTrackSlotState.Missing)), 0.0);
            series.Add(One(RecordingTrackSlot.WithValue(2f)), 0.1);
            series.Add(One(RecordingTrackSlot.WithValue(5f)), 0.2);
            series.Add(One(RecordingTrackSlot.WithValue(5f)), 0.3);
            series.Add(One(RecordingTrackSlot.WithValue(-1f)), 0.4);
            series.Add(One(RecordingTrackSlot.WithValue(3f)), 0.5);

            RecordingTrackSummary summary = series.Summarize()[0];

            Assert.That(summary.ValueFrames, Is.EqualTo(5));
            Assert.That(summary.MissingFrames, Is.EqualTo(1));
            Assert.That(summary.First, Is.EqualTo(2f));
            Assert.That(summary.FirstSeconds, Is.EqualTo(0.1));
            Assert.That(summary.Last, Is.EqualTo(3f));
            Assert.That(summary.Max, Is.EqualTo(5f));
            Assert.That(summary.MaxSeconds, Is.EqualTo(0.2));
            Assert.That(summary.Min, Is.EqualTo(-1f));
            Assert.That(summary.MinSeconds, Is.EqualTo(0.4));
            Assert.That(summary.ValueType, Is.EqualTo("number"));
        }

        /// <summary>
        /// What: NaN and infinities are kept as values but never become the minimum or maximum.
        /// </summary>
        [Test]
        public void Summarize_NonFinite_ExcludedFromExtremes()
        {
            RecordingTrackSeries series = NumberSeries();
            series.Add(One(RecordingTrackSlot.WithValue(float.NaN)), 0.0);
            series.Add(One(RecordingTrackSlot.WithValue(float.PositiveInfinity)), 0.1);
            series.Add(One(RecordingTrackSlot.WithValue(1f)), 0.2);

            RecordingTrackSummary summary = series.Summarize()[0];

            Assert.That(summary.Max, Is.EqualTo(1f));
            Assert.That(summary.Min, Is.EqualTo(1f));
            Assert.That(summary.First, Is.EqualTo("NaN"));
        }

        /// <summary>
        /// What: a track with only non-finite numbers has no extremes at all.
        /// </summary>
        [Test]
        public void Summarize_OnlyNonFinite_OmitsExtremes()
        {
            RecordingTrackSeries series = NumberSeries();
            series.Add(One(RecordingTrackSlot.WithValue(double.NaN)), 0.0);

            RecordingTrackSummary summary = series.Summarize()[0];

            Assert.That(summary.Min, Is.Null);
            Assert.That(summary.Max, Is.Null);
            Assert.That(summary.ValueFrames, Is.EqualTo(1));
        }

        /// <summary>
        /// What: a track that only ever failed keeps its counts and first error but has no value fields.
        /// </summary>
        [Test]
        public void Summarize_AllErrors_KeepsFirstErrorWithoutValues()
        {
            RecordingTrackSeries series = NumberSeries();
            series.Add(One(RecordingTrackSlot.WithError("first")), 0.0);
            series.Add(One(RecordingTrackSlot.WithError("second")), 0.1);

            RecordingTrackSummary summary = series.Summarize()[0];

            Assert.That(summary.ErrorFrames, Is.EqualTo(2));
            Assert.That(summary.FirstError, Is.EqualTo("first"));
            Assert.That(summary.First, Is.Null);
            Assert.That(summary.FirstSeconds, Is.Null);
        }

        /// <summary>
        /// What: integers are compared as integers, so values beyond double precision keep their order and full digits.
        /// </summary>
        [Test]
        public void Summarize_LargeIntegers_ComparedExactlyAndWrittenAsStrings()
        {
            RecordingTrackSeries series = new RecordingTrackSeries(
                new[] { Spec("P:C.n") },
                new[] { RecordingTrackValueKind.Integer },
                new[] { "P.n" });
            series.Add(One(RecordingTrackSlot.WithValue(9007199254740993L)), 0.0);
            series.Add(One(RecordingTrackSlot.WithValue(9007199254740992L)), 0.1);
            series.Add(One(RecordingTrackSlot.WithValue(ulong.MaxValue)), 0.2);

            RecordingTrackSummary summary = series.Summarize()[0];

            Assert.That(summary.Min, Is.EqualTo("9007199254740992"));
            Assert.That(summary.Max, Is.EqualTo("18446744073709551615"));
            Assert.That(summary.ValueType, Is.EqualTo("integer"));
        }

        /// <summary>
        /// What: per-frame values keep one entry per track, and issues are listed only when a slot has no value.
        /// </summary>
        [Test]
        public void Wire_ValuesAndIssues_KeepTrackOrder()
        {
            RecordingTrackSlot[] withIssue =
            {
                RecordingTrackSlot.WithValue(1.5f),
                RecordingTrackSlot.WithIssue(RecordingTrackSlotState.Ambiguous),
                RecordingTrackSlot.WithValue(true)
            };
            RecordingTrackSlot[] allValues = { RecordingTrackSlot.WithValue(1L), RecordingTrackSlot.WithValue("x") };

            List<object> values = RecordingTrackWire.ToValues(withIssue);
            List<string> issues = RecordingTrackWire.ToIssues(withIssue);

            Assert.That(values, Is.EqualTo(new object[] { 1.5f, null, true }));
            Assert.That(issues, Is.EqualTo(new[] { null, "ambiguous", null }));
            Assert.That(RecordingTrackWire.ToIssues(allValues), Is.Null);
        }

        /// <summary>
        /// What: per-frame values survive a JSON round trip unchanged, including ISO-looking strings and big integers.
        /// </summary>
        [Test]
        public void Wire_JsonRoundTrip_KeepsStringsAndBigIntegers()
        {
            RecordingTrackSlot[] slots =
            {
                RecordingTrackSlot.WithValue("2026-12-20T10:00:00Z"),
                RecordingTrackSlot.WithValue(9007199254740993L),
                RecordingTrackSlot.WithValue(double.NegativeInfinity)
            };
            FrameChangeSample sample = new FrameChangeSample { Values = RecordingTrackWire.ToValues(slots) };

            RecordingAnalysisDocument document = new RecordingAnalysisDocument();
            document.Samples.Add(sample);
            string json = JsonConvert.SerializeObject(document);
            RecordingAnalysisDocument read = RecordingAnalysisDocument.Parse(json);

            Assert.That(read.Samples[0].Values, Is.EqualTo(new object[] { "2026-12-20T10:00:00Z", "9007199254740993", "-Infinity" }));
        }

        /// <summary>
        /// What: labels are the object name plus members; a collision adds the component type, then a track number.
        /// </summary>
        [Test]
        public void Labels_Collisions_AreDisambiguated()
        {
            RecordingTrackSpec[] specs =
            {
                Spec("Level/Player:Rigidbody2D.velocity.y"),
                Spec("Player:Mover.velocity.y"),
                Spec("Enemy:Health._hp"),
                Spec("A/Enemy:Health._hp")
            };

            string[] labels = RecordingTrackLabels.Build(specs);

            Assert.That(labels, Is.EqualTo(new[]
            {
                "Player.Rigidbody2D.velocity.y",
                "Player.Mover.velocity.y",
                "Enemy.Health._hp#3",
                "Enemy.Health._hp#4"
            }));
        }
    }
}
