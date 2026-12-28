using System;
using System.Collections.Generic;
using System.Linq;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Measures the lines of one method through the shared line timing.
    /// </summary>
    internal sealed class LineRecording : IProfileRecording
    {
        private readonly LineTimingSession _session;
        private LineTimingReport _report;

        internal LineRecording(LineTimingSession session)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
        }

        // It adds up times and keeps none of them.
        public bool IsFull => false;

        public void End()
        {
            _report = _session.Stop();
        }

        public bool IsSettled()
        {
            return _report != null;
        }

        // --compare never reads the lines of a method, so there is nothing to keep.
        public ProfileResponse WriteAnswer(double measuredSeconds, IReadOnlyList<string> notes, bool keepForComparison)
        {
            return LineAnswer.Write(_report, measuredSeconds, notes);
        }

        public void Dispose()
        {
            _session.Dispose();
        }
    }

    /// <summary>
    /// Writes a line report as the answer of the command.
    /// </summary>
    internal static class LineAnswer
    {
        internal const int MostLines = 8;

        internal static ProfileResponse Write(LineTimingReport report, double measuredSeconds, IReadOnlyList<string> notes)
        {
            if (report == null)
            {
                throw new ArgumentNullException(nameof(report));
            }

            if (notes == null)
            {
                throw new ArgumentNullException(nameof(notes));
            }

            string seconds = ProfileNumberText.Seconds(measuredSeconds);
            string sentence = report.Calls == 0
                ? $"{report.MethodName} did not run in {seconds} s of Play Mode, so there is nothing to show. Measure while "
                    + "the game does what calls it, for example with --trigger."
                : $"{report.MethodName} ran {report.Calls} {(report.Calls == 1 ? "time" : "times")} in {seconds} s of Play "
                    + $"Mode and took {ProfileNumberText.Of(report.TotalMilliseconds)} ms.";
            IEnumerable<string> sentences = new[] { sentence }.Concat(notes);
            if (!string.IsNullOrEmpty(report.Note))
            {
                sentences = sentences.Append(report.Note);
            }

            string message = string.Join(" ", sentences);
            return report.Calls == 0
                ? new ProfileResponse { Success = false, Message = message }
                : new ProfileResponse { Message = message, Lines = WriteLines(report.Lines) };
        }

        private static List<LineEntry> WriteLines(IReadOnlyList<LineTime> lines)
        {
            double totalMs = lines.Sum(line => line.Milliseconds);
            return lines
                .Take(MostLines)
                .Select(line => new LineEntry
                {
                    At = $"{line.File}:{line.Line}",
                    Code = line.Code,
                    Share = totalMs > 0.0 ? Math.Round(100.0 * line.Milliseconds / totalMs, 1) : 0.0,
                    Ms = ProfileNumberText.Round(line.Milliseconds),
                    Runs = line.Runs
                })
                .ToList();
        }
    }
}
