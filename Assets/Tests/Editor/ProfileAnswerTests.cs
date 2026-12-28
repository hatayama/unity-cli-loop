using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies what a caller reads after a measurement: the message, the entries, and the comparison with the one before.
    /// </summary>
    public class ProfileAnswerTests
    {
        private static ProfileCoverage Complete => ProfileCoverage.Of(5.0, 5.0, 1, 1);

        /// <summary>
        /// Verifies the message of a measurement without anything special, which ends with the command for the slowest method.
        /// </summary>
        [Test]
        public void Message_SaysWhatWasRecordedAndWhereToLookNext()
        {
            ProfileResponse answer = Write(Measurement(1364, Slow("Spiker.Update()", "Spiker.Update", 26, 180.51, 204.94)));

            Assert.That(
                answer.Message,
                Is.EqualTo("Recorded 5.0 s of Play Mode, 1364 frames. 26 frames took longer than 16.7 ms. "
                    + "To see which of its lines take the time: uloop profile --lines Spiker.Update"));
            Assert.That(answer.Success, Is.True);
        }

        /// <summary>
        /// Verifies no lines are offered when the slowest frames are the engine's.
        /// </summary>
        [Test]
        public void Message_WhenNoProjectMethodIsSlow_OffersNoLines()
        {
            ProfileResponse answer = Write(Measurement(10, Slow("Camera.Render", null, 1, 20, 20)));

            Assert.That(answer.Message, Does.EndWith("1 frame took longer than 16.7 ms."));
        }

        /// <summary>
        /// Verifies missing frames are not claimed as measured: the message says which part the numbers cover and why, and a
        /// few frames missing at the ends are not worth a word.
        /// </summary>
        [TestCase(2.6, 8000, "but the numbers cover only 2.6 s of it, the first 4000 frames; the others were not ready")]
        [TestCase(2.6, 4002, "Recorded 5.0 s of Play Mode, 4000 frames.")]
        [TestCase(4.9, 4100, "Recorded 5.0 s of Play Mode, 4000 frames.")]
        public void Message_SaysWhatTheNumbersCover(double readSeconds, int gameFrames, string expected)
        {
            ProfileCoverage coverage = ProfileCoverage.Of(5.0, readSeconds, gameFrames, 4000);

            ProfileResponse answer = ProfileAnswer.Write(
                Measurement(4000), new ProfileRun(5.0, coverage, new string[0]), _ => null, false, null);

            Assert.That(answer.Message, Does.Contain(expected));
        }

        /// <summary>
        /// Verifies the conditions that change the numbers are named only when they apply.
        /// </summary>
        [TestCase(true, false, "Code Optimization is Debug", "Deep Profile")]
        [TestCase(false, true, "Deep Profile is on", "Code Optimization")]
        public void Message_NamesConditionsOnlyWhenTheyApply(bool debug, bool deep, string named, string notNamed)
        {
            ProfileMeasurement measurement = Measurement(10);
            measurement.Conditions.IsDebugCode = debug;
            measurement.Conditions.IsDeepProfile = deep;

            ProfileResponse answer = Write(measurement);

            Assert.That(answer.Message, Does.Contain(named).And.Not.Contain(notNamed));
        }

        /// <summary>
        /// Verifies a measurement without a frame fails and passes on why, instead of answering with zeros.
        /// </summary>
        [Test]
        public void Write_WithoutFrames_FailsWithTheReason()
        {
            ProfileResponse answer = ProfileAnswer.Write(
                Measurement(0), new ProfileRun(1.0, Complete, new[] { "Play Mode was paused." }), _ => null, false, null);

            Assert.That(answer.Success, Is.False);
            Assert.That(answer.Message,
                Is.EqualTo("No frame of the game was recorded in 1.0 s. Play Mode was paused."));
            Assert.That(answer.SlowFrames, Is.Null);
        }

        /// <summary>
        /// Verifies the lists are cut to what a reader needs and rounded, and an item that rounds to no time is left out.
        /// </summary>
        [Test]
        public void Write_CutsAndRoundsTheLists()
        {
            ProfileMeasurement measurement = Measurement(
                100, Enumerable.Range(0, 7).Select(index => Slow("Cause" + index, null, 1, 20.123, 20.123)).ToArray());
            measurement.Numbers.Times = new List<TimePerFrame> { Time("A", 2.891), Time("B", 0.001) };
            measurement.Numbers.Garbage = Enumerable.Range(1, 5)
                .Select(index => new GarbagePerFrame { Name = "G" + index, Bytes = 100.4 / index }).ToList();

            ProfileResponse answer = Write(measurement);

            Assert.That(answer.SlowFrames.Count, Is.EqualTo(5));
            Assert.That(answer.SlowFrames[0].MedianMs, Is.EqualTo(20.1));
            Assert.That(answer.MostTimePerFrame.Select(time => (time.Name, time.Ms)), Is.EqualTo(new[] { ("A", 2.89) }));
            Assert.That(answer.MostGarbagePerFrame.Select(garbage => (garbage.Name, garbage.Bytes)),
                Is.EqualTo(new[] { ("G1", 100L), ("G2", 50L), ("G3", 33L) }));
        }

        /// <summary>
        /// Verifies two calls on one line are one entry with its place, and code outside the project keeps the method alone.
        /// </summary>
        [Test]
        public void MostGarbagePerFrame_JoinsTheCallsOfOneLine()
        {
            ProfileMeasurement measurement = Measurement(10);
            measurement.Numbers.Garbage = new List<GarbagePerFrame>
            {
                new GarbagePerFrame { Name = "Library.Tick()", Site = 0, Bytes = 50 },
                new GarbagePerFrame { Name = "Spiker.Update()", Site = 1, Bytes = 40 },
                new GarbagePerFrame { Name = "Spiker.Update()", Site = 2, Bytes = 30 }
            };

            ProfileResponse answer = ProfileAnswer.Write(
                measurement,
                new ProfileRun(5.0, Complete, new string[0]),
                site => site == 0 ? null : new AllocationPlace("Spiker.Rebuild()", "Assets/Spiker.cs:23"),
                false,
                null);

            Assert.That(
                answer.MostGarbagePerFrame.Select(garbage => (garbage.Name, garbage.At, garbage.Bytes)),
                Is.EqualTo(new[] { ("Spiker.Rebuild()", "Assets/Spiker.cs:23", 70L), ("Library.Tick()", null, 50L) }));
        }

        /// <summary>
        /// Verifies a fixed cause stays visible with zero frames and its earlier numbers, next to what is still slow.
        /// </summary>
        [Test]
        public void Compare_ShowsWhatIsNotSlowAnyMore()
        {
            ProfileMeasurement before = Measurement(
                1000, Slow("Spiker.Update()", null, 22, 180.5, 204.9), Slow("Spawner.Update()", null, 4, 18.7, 21.2));
            before.Numbers.Times = new List<TimePerFrame> { Time("Spiker.Update()", 2.89) };
            before.Numbers.GarbageBytes = 35091.4;
            ProfileMeasurement now = Measurement(1200, Slow("Spawner.Update()", null, 5, 18.0, 20.0));
            now.Numbers.Times = new List<TimePerFrame> { Time("Spawner.Update()", 0.1), Time("Spiker.Update()", 0.02) };
            now.Numbers.GarbageBytes = 12.6;

            ProfileResponse answer = Compare(now, before);

            Assert.That(answer.Before.Frames, Is.EqualTo(1000));
            Assert.That(answer.Before.MeasuredAt, Is.EqualTo(before.MeasuredAt));
            Assert.That(answer.GarbageBytesPerFrame, Is.EqualTo(13));
            Assert.That(answer.Before.GarbageBytesPerFrame, Is.EqualTo(35091));
            Assert.That(
                answer.SlowFrames.Select(entry => (entry.Cause, entry.Frames, entry.BeforeFrames, entry.BeforeWorstMs)),
                Is.EqualTo(new (string, int, int?, double?)[]
                {
                    ("Spawner.Update()", 5, 4, 21.2),
                    ("Spiker.Update()", 0, 22, 204.9)
                }));
            Assert.That(
                answer.MostTimePerFrame.Select(time => (time.Name, time.Ms, time.BeforeMs)),
                Is.EqualTo(new (string, double, double?)[]
                {
                    ("Spawner.Update()", 0.1, 0.0),
                    ("Spiker.Update()", 0.02, 2.89)
                }));
        }

        /// <summary>
        /// Verifies what was among the slowest before is shown with its present numbers also when others are slower now, and
        /// that nothing is called fixed which the answer before did not show.
        /// </summary>
        [Test]
        public void Compare_ShowsWhatWasSlowestBefore_WhenOthersAreSlowerNow()
        {
            SlowFrameCause[] others = Enumerable.Range(0, 5).Select(index => Slow("New" + index, null, 9, 30.0, 40.0)).ToArray();
            SlowFrameCause[] oldOnes = Enumerable.Range(0, 5).Select(index => Slow("Old" + index, null, 8, 50.0, 60.0)).ToArray();
            ProfileMeasurement before = Measurement(1000, oldOnes.Append(Slow("Rare", null, 1, 17.0, 17.0)).ToArray());
            ProfileMeasurement now = Measurement(1000, others.Append(Slow("Old0", null, 2, 18.0, 19.0)).ToArray());

            ProfileResponse answer = Compare(now, before);

            Assert.That(
                answer.SlowFrames.Skip(5).Select(entry => (entry.Cause, entry.Frames, entry.BeforeFrames)),
                Is.EqualTo(new (string, int, int?)[]
                {
                    ("Old0", 2, 8), ("Old1", 0, 8), ("Old2", 0, 8), ("Old3", 0, 8), ("Old4", 0, 8)
                }));
            Assert.That(answer.SlowFrames[5].MedianMs, Is.EqualTo(18.0));
        }

        /// <summary>
        /// Verifies numbers taken under other conditions are not put side by side, and the message says why.
        /// </summary>
        [TestCase(true, 16.7, false, "Code Optimization was Release and is now Debug")]
        [TestCase(false, 33.3, false, "--slow-frame-ms was 16.7 and is now 33.3")]
        [TestCase(false, 16.7, true, "it was taken without --allocations")]
        public void Compare_WhenTheConditionsDiffer_DoesNotCompare(
            bool debug, double slowFrameMs, bool allocations, string reason)
        {
            ProfileMeasurement now = Measurement(10);
            now.Conditions.IsDebugCode = debug;
            now.Conditions.SlowFrameMs = slowFrameMs;
            now.Conditions.RecordsAllocations = allocations;

            ProfileResponse answer = Compare(now, Measurement(10));

            Assert.That(answer.Message, Does.Contain(reason));
            Assert.That(answer.Before, Is.Null);
        }

        /// <summary>
        /// Verifies the first --compare says that there is nothing to compare with.
        /// </summary>
        [Test]
        public void Compare_WithoutAnEarlierMeasurement_SaysSo()
        {
            ProfileResponse answer = Compare(Measurement(10), null);

            Assert.That(answer.Message, Does.Contain("There is no earlier measurement to compare with"));
            Assert.That(answer.Success, Is.True);
        }

        /// <summary>
        /// Verifies a measurement read back from its file compares as the original does, and a damaged file is the same as none.
        /// </summary>
        [Test]
        public void Store_ReturnsWhatItWrote_AndNothingForADamagedFile()
        {
            string directory = Path.Combine(Path.GetTempPath(), "uloop-profile-" + Guid.NewGuid().ToString("N"));
            try
            {
                ProfileMeasurementStore store = new ProfileMeasurementStore(directory);
                Assert.That(store.Read(), Is.Null);

                store.Write(Measurement(1000, Slow("Spiker.Update()", "Spiker.Update", 22, 180.5, 204.9)));
                ProfileResponse answer = Compare(Measurement(1200), store.Read());
                Assert.That(answer.SlowFrames.Single().BeforeFrames, Is.EqualTo(22));

                File.WriteAllText(Directory.GetFiles(directory).Single(), "{ \"Numbers\": ");
                Assert.That(store.Read(), Is.Null);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static ProfileResponse Write(ProfileMeasurement measurement)
        {
            return ProfileAnswer.Write(
                measurement, new ProfileRun(5.0, Complete, new string[0]), _ => null, false, null);
        }

        private static ProfileResponse Compare(ProfileMeasurement now, ProfileMeasurement before)
        {
            return ProfileAnswer.Write(now, new ProfileRun(5.0, Complete, new string[0]), _ => null, true, before);
        }

        private static ProfileMeasurement Measurement(int frames, params SlowFrameCause[] slowFrames)
        {
            return new ProfileMeasurement
            {
                MeasuredAt = "2020-01-01 10:00:00",
                Conditions = new ProfileConditions { SlowFrameMs = 16.7 },
                Numbers = new ProfileNumbers
                {
                    Frames = frames,
                    SlowFrameCount = slowFrames.Sum(cause => cause.Frames),
                    SlowFrames = slowFrames.ToList()
                }
            };
        }

        private static SlowFrameCause Slow(string cause, string linesTarget, int frames, double medianMs, double worstMs)
        {
            return new SlowFrameCause
            {
                Cause = cause,
                LinesTarget = linesTarget,
                Frames = frames,
                MedianMs = medianMs,
                WorstMs = worstMs,
                TotalMs = medianMs * frames
            };
        }

        private static TimePerFrame Time(string name, double milliseconds)
        {
            return new TimePerFrame { Name = name, Milliseconds = milliseconds };
        }
    }
}
