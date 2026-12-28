using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// How a measurement was taken, as far as it changes the numbers.
    /// </summary>
    internal sealed class ProfileConditions
    {
        public double SlowFrameMs { get; set; }

        public bool IsDebugCode { get; set; }

        public bool IsDeepProfile { get; set; }

        public bool RecordsAllocations { get; set; }

        /// <summary>
        /// Says why comparing with an earlier measurement would mislead, or null when it does not.
        /// </summary>
        internal string FindDifference(ProfileConditions earlier)
        {
            if (earlier == null)
            {
                throw new ArgumentNullException(nameof(earlier));
            }

            if (IsDebugCode != earlier.IsDebugCode)
            {
                return $"Code Optimization was {OptimizationName(earlier)} and is now {OptimizationName(this)}";
            }

            if (Math.Abs(SlowFrameMs - earlier.SlowFrameMs) > 0.0001)
            {
                return $"--slow-frame-ms was {ProfileNumberText.Of(earlier.SlowFrameMs)} and is now "
                    + ProfileNumberText.Of(SlowFrameMs);
            }

            if (IsDeepProfile != earlier.IsDeepProfile)
            {
                return IsDeepProfile ? "Deep Profile was off and is now on" : "Deep Profile was on and is now off";
            }

            if (RecordsAllocations != earlier.RecordsAllocations)
            {
                return RecordsAllocations
                    ? "it was taken without --allocations, which slows the game down"
                    : "it was taken with --allocations, which slows the game down";
            }

            return null;
        }

        private static string OptimizationName(ProfileConditions conditions)
        {
            return conditions.IsDebugCode ? "Debug" : "Release";
        }
    }
}
