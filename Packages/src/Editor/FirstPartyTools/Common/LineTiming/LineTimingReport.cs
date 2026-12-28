using System;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The time a finished line measurement saw. The cost of measuring is already taken out.
    /// </summary>
    public sealed class LineTimingReport
    {
        /// <summary>The measured method as C# writes it, for example <c>Game.Spawner.Update()</c>.</summary>
        public string MethodName { get; }

        /// <summary>How often the named method ran. Zero means that nothing was measured.</summary>
        public long Calls { get; }

        /// <summary>The time spent in the named method, everything it called included.</summary>
        public double TotalMilliseconds { get; }

        /// <summary>
        /// The lines that took time, the slowest first. A line's time includes what it called, except project methods whose
        /// lines are listed themselves.
        /// </summary>
        public IReadOnlyList<LineTime> Lines { get; }

        /// <summary>
        /// What the reader must know to trust the numbers, for example that a method changed while it was measured. Null when
        /// there is nothing to add.
        /// </summary>
        public string Note { get; }

        internal LineTimingReport(
            string methodName,
            long calls,
            double totalMilliseconds,
            IReadOnlyList<LineTime> lines,
            string note)
        {
            if (string.IsNullOrEmpty(methodName))
            {
                throw new ArgumentException("A report names the method it measured.", nameof(methodName));
            }

            if (lines == null)
            {
                throw new ArgumentNullException(nameof(lines));
            }

            MethodName = methodName;
            Calls = calls;
            TotalMilliseconds = totalMilliseconds;
            Lines = lines;
            Note = note;
        }
    }

    /// <summary>
    /// The time of one source line.
    /// </summary>
    public sealed class LineTime
    {
        /// <summary>Project-relative path with forward slashes.</summary>
        public string File { get; }

        /// <summary>1-based line in the source the running code was compiled from.</summary>
        public int Line { get; }

        /// <summary>The text of that line without its indentation, or empty when the source cannot be read.</summary>
        public string Code { get; }

        /// <summary>The method the line belongs to, as C# writes it.</summary>
        public string MethodName { get; }

        public double Milliseconds { get; }

        /// <summary>How often the line ran.</summary>
        public long Runs { get; }

        internal LineTime(string file, int line, string code, string methodName, double milliseconds, long runs)
        {
            File = file;
            Line = line;
            Code = code;
            MethodName = methodName;
            Milliseconds = milliseconds;
            Runs = runs;
        }
    }
}
