using System;
using System.Collections.Generic;
using System.Linq;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Writes a finished measurement as the answer of the command: rounded, cut to the entries that matter, and with the
    /// earlier numbers beside them when a comparison was asked for.
    /// </summary>
    internal static class ProfileAnswer
    {
        internal const int MostSlowFrames = 5;
        internal const int MostTimes = 5;
        internal const int MostGarbage = 3;

        private const string NothingToCompareNote =
            "There is no earlier measurement to compare with; the next --compare compares with this one.";
        private const string DebugNote =
            "Code Optimization is Debug, so C# ran slower than in a build.";
        private const string DeepProfileNote =
            "Deep Profile is on, which makes every method call slower.";

        /// <summary>
        /// Writes the answer. <paramref name="places"/> gives the place behind a site number of the garbage entries, or
        /// null when it is not in the project. <paramref name="earlier"/> is only read when a comparison is wanted.
        /// </summary>
        internal static ProfileResponse Write(
            ProfileMeasurement measurement,
            ProfileRun run,
            Func<ulong, AllocationPlace> places,
            bool compare,
            ProfileMeasurement earlier)
        {
            if (measurement == null)
            {
                throw new ArgumentNullException(nameof(measurement));
            }

            if (run == null)
            {
                throw new ArgumentNullException(nameof(run));
            }

            if (places == null)
            {
                throw new ArgumentNullException(nameof(places));
            }

            ProfileNumbers numbers = measurement.Numbers;
            if (numbers.Frames == 0)
            {
                return new ProfileResponse { Success = false, Message = WriteEmptyMessage(run) };
            }

            string difference = earlier == null ? null : measurement.Conditions.FindDifference(earlier.Conditions);
            ProfileMeasurement before = compare && difference == null ? earlier : null;
            return new ProfileResponse
            {
                Message = WriteMessage(measurement, run, compare ? WriteCompareNote(earlier, difference) : null),
                MedianMs = ProfileNumberText.Round(numbers.MedianMs),
                P95Ms = ProfileNumberText.Round(numbers.P95Ms),
                WorstMs = ProfileNumberText.Round(numbers.WorstMs),
                GarbageBytesPerFrame = WriteBytes(numbers.GarbageBytes),
                Before = WriteBefore(before),
                SlowFrames = WriteSlowFrames(numbers, before?.Numbers),
                MostTimePerFrame = WriteTimes(numbers, before?.Numbers),
                MostGarbagePerFrame = WriteGarbage(numbers, places)
            };
        }

        private static string WriteEmptyMessage(ProfileRun run)
        {
            List<string> sentences = new List<string>
            {
                $"No frame of the game was recorded in {ProfileNumberText.Seconds(run.MeasuredSeconds)} s."
            };
            sentences.AddRange(run.Notes);
            if (run.Notes.Count == 0)
            {
                sentences.Add("The game did not advance while it was measured; measure longer with --seconds.");
            }

            return string.Join(" ", sentences);
        }

        private static string WriteMessage(ProfileMeasurement measurement, ProfileRun run, string compareNote)
        {
            ProfileNumbers numbers = measurement.Numbers;
            List<string> sentences = new List<string>
            {
                WriteCoverage(numbers, run),
                WriteSlowCount(numbers, measurement.Conditions.SlowFrameMs)
            };
            sentences.AddRange(run.Notes);
            if (measurement.Conditions.IsDebugCode)
            {
                sentences.Add(DebugNote);
            }

            if (measurement.Conditions.IsDeepProfile)
            {
                sentences.Add(DeepProfileNote);
            }

            if (compareNote != null)
            {
                sentences.Add(compareNote);
            }

            string linesTarget = numbers.SlowFrames.FirstOrDefault()?.LinesTarget;
            if (linesTarget != null)
            {
                sentences.Add($"To see which of its lines take the time: uloop profile --lines {linesTarget}");
            }

            return string.Join(" ", sentences);
        }

        private static string WriteCoverage(ProfileNumbers numbers, ProfileRun run)
        {
            string measured = ProfileNumberText.Seconds(run.MeasuredSeconds);
            if (run.Coverage.IsComplete)
            {
                return $"Recorded {measured} s of Play Mode, {Count(numbers.Frames, "frame")}.";
            }

            string covered = $"Measured {measured} s of Play Mode, but the numbers cover only "
                + $"{ProfileNumberText.Seconds(run.Coverage.Seconds)} s of it, the ";
            return run.Coverage.HasTheLastFrames
                ? $"{covered}last {Count(numbers.Frames, "frame")}, because more would take too much memory. "
                    + "A shorter measurement covers all of it."
                : $"{covered}first {Count(numbers.Frames, "frame")}; the others were not ready when it ended.";
        }

        private static string WriteSlowCount(ProfileNumbers numbers, double slowFrameMs)
        {
            string limit = ProfileNumberText.Of(slowFrameMs);
            return numbers.SlowFrameCount == 0
                ? $"No frame took longer than {limit} ms."
                : $"{Count(numbers.SlowFrameCount, "frame")} took longer than {limit} ms.";
        }

        private static string Count(int count, string noun)
        {
            return count == 1 ? $"{count} {noun}" : $"{count} {noun}s";
        }

        private static string WriteCompareNote(ProfileMeasurement earlier, string difference)
        {
            if (earlier == null)
            {
                return NothingToCompareNote;
            }

            return difference == null
                ? null
                : $"Not compared with the measurement of {earlier.MeasuredAt}: {difference}. "
                    + "The next --compare compares with this one.";
        }

        private static ProfileBefore WriteBefore(ProfileMeasurement before)
        {
            if (before == null)
            {
                return null;
            }

            return new ProfileBefore
            {
                MeasuredAt = before.MeasuredAt,
                Frames = before.Numbers.Frames,
                SlowFrameCount = before.Numbers.SlowFrameCount,
                MedianMs = ProfileNumberText.Round(before.Numbers.MedianMs),
                P95Ms = ProfileNumberText.Round(before.Numbers.P95Ms),
                WorstMs = ProfileNumberText.Round(before.Numbers.WorstMs),
                GarbageBytesPerFrame = WriteBytes(before.Numbers.GarbageBytes)
            };
        }

        private static List<SlowFrameEntry> WriteSlowFrames(ProfileNumbers numbers, ProfileNumbers before)
        {
            List<SlowFrameEntry> entries = numbers.SlowFrames
                .Take(MostSlowFrames)
                .Select(cause => WriteSlowFrame(cause, before))
                .ToList();
            if (before == null)
            {
                return entries;
            }

            HashSet<string> current = new HashSet<string>(numbers.SlowFrames.Select(cause => cause.Cause));
            entries.AddRange(before.SlowFrames
                .Where(cause => !current.Contains(cause.Cause))
                .Take(MostSlowFrames)
                .Select(cause => new SlowFrameEntry
                {
                    Cause = cause.Cause,
                    Frames = 0,
                    BeforeFrames = cause.Frames,
                    BeforeMedianMs = ProfileNumberText.Round(cause.MedianMs),
                    BeforeWorstMs = ProfileNumberText.Round(cause.WorstMs)
                }));
            return entries;
        }

        private static SlowFrameEntry WriteSlowFrame(SlowFrameCause cause, ProfileNumbers before)
        {
            SlowFrameEntry entry = new SlowFrameEntry
            {
                Cause = cause.Cause,
                Frames = cause.Frames,
                MedianMs = ProfileNumberText.Round(cause.MedianMs),
                WorstMs = ProfileNumberText.Round(cause.WorstMs)
            };
            if (before == null)
            {
                return entry;
            }

            SlowFrameCause earlier = before.SlowFrames.FirstOrDefault(other => other.Cause == cause.Cause);
            entry.BeforeFrames = earlier?.Frames ?? 0;
            entry.BeforeMedianMs = earlier == null ? (double?)null : ProfileNumberText.Round(earlier.MedianMs);
            entry.BeforeWorstMs = earlier == null ? (double?)null : ProfileNumberText.Round(earlier.WorstMs);
            return entry;
        }

        // With a comparison, what took the most time before is listed too, or a fix would make its entry disappear.
        private static List<TimeEntry> WriteTimes(ProfileNumbers numbers, ProfileNumbers before)
        {
            List<string> names = MostTimeNames(numbers);
            if (before == null)
            {
                return names
                    .Select(name => new TimeEntry { Name = name, Ms = TimeOf(numbers, name) })
                    .ToList();
            }

            return names
                .Union(MostTimeNames(before))
                .Select(name => new TimeEntry
                {
                    Name = name,
                    Ms = TimeOf(numbers, name),
                    BeforeMs = TimeOf(before, name)
                })
                .ToList();
        }

        private static List<string> MostTimeNames(ProfileNumbers numbers)
        {
            return numbers.Times
                .Take(MostTimes)
                .Where(time => ProfileNumberText.Round(time.Milliseconds) > 0.0)
                .Select(time => time.Name)
                .ToList();
        }

        private static double TimeOf(ProfileNumbers numbers, string name)
        {
            TimePerFrame time = numbers.Times.FirstOrDefault(other => other.Name == name);
            return time == null ? 0.0 : ProfileNumberText.Round(time.Milliseconds);
        }

        private static List<GarbageEntry> WriteGarbage(ProfileNumbers numbers, Func<ulong, AllocationPlace> places)
        {
            // Several calls on one line are one place, so the sites are joined before the largest are chosen.
            return numbers.Garbage
                .Select(garbage => (garbage.Name, garbage.Bytes, Place: places(garbage.Site)))
                .GroupBy(garbage => (Name: garbage.Place?.MethodName ?? garbage.Name, garbage.Place?.At))
                .Select(group => new GarbageEntry
                {
                    Name = group.Key.Name,
                    At = group.Key.At,
                    Bytes = WriteBytes(group.Sum(garbage => garbage.Bytes))
                })
                .Where(entry => entry.Bytes > 0)
                .OrderByDescending(entry => entry.Bytes)
                .Take(MostGarbage)
                .ToList();
        }

        private static long WriteBytes(double bytes)
        {
            return (long)Math.Round(bytes);
        }
    }

    /// <summary>
    /// Where in the project an allocation was made.
    /// </summary>
    internal sealed class AllocationPlace
    {
        internal AllocationPlace(string methodName, string at)
        {
            MethodName = methodName;
            At = at ?? throw new ArgumentNullException(nameof(at));
        }

        /// <summary>The method, or null when only the place is known.</summary>
        internal string MethodName { get; }

        /// <summary>
        /// Project-relative path and line, for example <c>Assets/Spawner.cs:20</c>, or the path alone when no line is known.
        /// </summary>
        internal string At { get; }
    }
}
