using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The place behind all logs the Console held at one moment. A caller keeps its text and gives it back to read only what
    /// was logged later.
    /// </summary>
    public sealed class ConsoleLogPosition
    {
        private static readonly Regex TextPattern =
            new(@"\A(?<entries>[0-9]+)-(?<reported>[0-9]+)-(?<end>[0-9a-f]{4})\z", RegexOptions.CultureInvariant);

        private readonly int _reportedLogCount;
        private readonly string _endFingerprint;

        private ConsoleLogPosition(int entryCount, int reportedLogCount, string endFingerprint)
        {
            EntryCount = entryCount;
            _reportedLogCount = reportedLogCount;
            _endFingerprint = endFingerprint;
        }

        /// <summary>
        /// Number of Console entries in front of this position.
        /// </summary>
        internal int EntryCount { get; }

        /// <summary>
        /// Returns the position behind all entries of the Console. reportedLogCount counts the logs Unity reported to its
        /// handlers, and identifyEnd gives text that tells the end of the first n entries from other entries.
        /// </summary>
        internal static ConsoleLogPosition AtEndOf(int entryCount, int reportedLogCount, Func<int, string> identifyEnd)
        {
            return new ConsoleLogPosition(entryCount, reportedLogCount, Fingerprint(identifyEnd(entryCount)));
        }

        /// <summary>
        /// Reads a position back from its text. Returns false for text that is none.
        /// </summary>
        public static bool TryParse(string text, out ConsoleLogPosition position)
        {
            position = null;
            Match match = TextPattern.Match(text ?? string.Empty);
            if (!match.Success
                || !TryParseCount(match.Groups["entries"], out int entryCount)
                || !TryParseCount(match.Groups["reported"], out int reportedLogCount))
            {
                return false;
            }

            position = new ConsoleLogPosition(entryCount, reportedLogCount, match.Groups["end"].Value);
            return true;
        }

        /// <summary>
        /// Returns whether the Console still holds everything that was in front of this position, so that only later logs are
        /// behind it.
        /// </summary>
        internal bool IsStillIn(int entryCount, int reportedLogCount, Func<int, string> identifyEnd)
        {
            int newEntryCount = entryCount - EntryCount;
            int newReportedLogCount = reportedLogCount - _reportedLogCount;
            // The reported logs become fewer only when another Editor run counts them.
            if (newEntryCount < 0 || newReportedLogCount < 0)
            {
                return false;
            }

            // Two signs, because each misses what the other sees. More reported logs than new entries means that older
            // entries went, but Unity does not report every log. The entries in front of the position tell by their time
            // and text, but the same logs can come again within the second their time is given in.
            return newEntryCount >= newReportedLogCount
                && Fingerprint(identifyEnd(EntryCount)) == _endFingerprint;
        }

        public override string ToString()
        {
            return $"{EntryCount}-{_reportedLogCount}-{_endFingerprint}";
        }

        private static bool TryParseCount(Group digits, out int count)
        {
            return int.TryParse(digits.Value, NumberStyles.None, CultureInfo.InvariantCulture, out count);
        }

        // Only four digits, because every answer carries a position and the reported logs already catch nearly every clear.
        private static string Fingerprint(string text)
        {
            using SHA256 sha256 = SHA256.Create();
            byte[] hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(text));
            return $"{hash[0]:x2}{hash[1]:x2}";
        }
    }
}
