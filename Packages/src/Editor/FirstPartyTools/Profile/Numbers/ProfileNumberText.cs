using System;
using System.Globalization;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Rounds the numbers of an answer to what a reader can use: two decimals below ten, one above.
    /// </summary>
    internal static class ProfileNumberText
    {
        internal static double Round(double value)
        {
            return Math.Round(value, value < 10.0 ? 2 : 1);
        }

        internal static string Of(double value)
        {
            return Round(value).ToString(CultureInfo.InvariantCulture);
        }

        internal static string Seconds(double seconds)
        {
            return seconds.ToString("F1", CultureInfo.InvariantCulture);
        }
    }
}
