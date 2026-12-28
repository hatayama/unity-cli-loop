using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The options of a start, checked: a measurement of frames, or of the lines of one method.
    /// </summary>
    internal sealed class ProfileOptions
    {
        internal const double DefaultSlowFrameMs = 16.7;

        private const string StopOptionsMessage =
            "--action stop takes no other option: --slow-frame-ms, --compare, --allocations and --lines belong to the "
            + "start of a measurement. Run stop without them, then measure again with them.";

        private ProfileOptions(double slowFrameMs, bool compare, bool recordAllocations, string linesMethod)
        {
            SlowFrameMs = slowFrameMs;
            Compare = compare;
            RecordAllocations = recordAllocations;
            LinesMethod = linesMethod;
        }

        internal double SlowFrameMs { get; }

        internal bool Compare { get; }

        internal bool RecordAllocations { get; }

        /// <summary>The method whose lines are measured, or null when the frames are.</summary>
        internal string LinesMethod { get; }

        /// <summary>
        /// Says what is wrong with the parameters, or null when they fit together.
        /// </summary>
        internal static string FindProblem(ProfileSchema parameters)
        {
            if (parameters == null)
            {
                throw new ArgumentNullException(nameof(parameters));
            }

            if (!Enum.IsDefined(typeof(ProfileAction), parameters.Action))
            {
                return "--action must be start or stop.";
            }

            bool hasFrameOption = parameters.SlowFrameMs.HasValue || parameters.Compare || parameters.Allocations;
            bool measuresLines = !string.IsNullOrEmpty(parameters.Lines);
            if (parameters.Action == ProfileAction.stop)
            {
                return hasFrameOption || measuresLines ? StopOptionsMessage : null;
            }

            if (measuresLines && hasFrameOption)
            {
                return $"--lines measures the lines of one method, not the frames, so {FrameOptionName(parameters)} has no "
                    + "meaning with it. Leave one of the two out.";
            }

            if (parameters.SlowFrameMs.HasValue && !(parameters.SlowFrameMs.Value > 0f))
            {
                return $"--slow-frame-ms must be greater than 0, got {parameters.SlowFrameMs.Value}. Pass the longest time "
                    + "in milliseconds a frame may take, for example 33.3 for 30 frames per second.";
            }

            return null;
        }

        internal static ProfileOptions FromStart(ProfileSchema parameters)
        {
            string problem = FindProblem(parameters);
            if (problem != null)
            {
                throw new ArgumentException(problem, nameof(parameters));
            }

            // Through decimal, because the float nearest to 33.3 becomes 33.299999 as a double.
            double slowFrameMs = parameters.SlowFrameMs.HasValue
                ? (double)(decimal)parameters.SlowFrameMs.Value
                : DefaultSlowFrameMs;
            string linesMethod = string.IsNullOrEmpty(parameters.Lines) ? null : parameters.Lines;
            return new ProfileOptions(slowFrameMs, parameters.Compare, parameters.Allocations, linesMethod);
        }

        private static string FrameOptionName(ProfileSchema parameters)
        {
            if (parameters.Compare)
            {
                return "--compare";
            }

            return parameters.Allocations ? "--allocations" : "--slow-frame-ms";
        }
    }
}
