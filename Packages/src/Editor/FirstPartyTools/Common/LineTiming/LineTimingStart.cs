using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What came of starting a line measurement: a running session, or the reason why there is none.
    /// </summary>
    public sealed class LineTimingStart
    {
        /// <summary>The running measurement, or null when it was refused.</summary>
        public LineTimingSession Session { get; }

        /// <summary>
        /// Why nothing is measured, written for the caller of the command and with what to do instead. Null when it runs.
        /// </summary>
        public string Refusal { get; }

        private LineTimingStart(LineTimingSession session, string refusal)
        {
            Session = session;
            Refusal = refusal;
        }

        internal static LineTimingStart Running(LineTimingSession session)
        {
            if (session == null)
            {
                throw new ArgumentNullException(nameof(session));
            }

            return new LineTimingStart(session, null);
        }

        internal static LineTimingStart Refused(string reason)
        {
            if (string.IsNullOrEmpty(reason))
            {
                throw new ArgumentException("A refused measurement needs a reason.", nameof(reason));
            }

            return new LineTimingStart(null, reason);
        }
    }
}
