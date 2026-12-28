using System;
using System.Collections.Generic;
using System.Linq;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// One running measurement of how long each source line of a method takes on the main thread, including the lines of
    /// the project methods it calls. It works on the running game, without a compile or a domain reload.
    /// The measured code goes back to normal when the measurement is stopped or disposed.
    /// </summary>
    public sealed class LineTimingSession : IDisposable
    {
        private readonly NamedMethods _named;
        private readonly IReadOnlyList<MeasuredMethod> _methods;
        private readonly IReadOnlyList<string> _reasonsAgainstNamed;
        private readonly ScriptFiles _files;
        private readonly StatementTimes _times;
        private bool _hasEnded;

        private LineTimingSession(
            NamedMethods named,
            IReadOnlyList<MeasuredMethod> methods,
            IReadOnlyList<string> reasonsAgainstNamed,
            ScriptFiles files,
            StatementTimes times)
        {
            _named = named;
            _methods = methods;
            _reasonsAgainstNamed = reasonsAgainstNamed;
            _files = files;
            _times = times;
        }

        /// <summary>
        /// Starts measuring a method named as <c>Type.Method</c>, with the namespace and the outer types when the short name is
        /// not unique. Overloads are measured together; a coroutine or async method is measured in the code it runs.
        /// Only one measurement can run at a time. Call it on the main thread.
        /// </summary>
        public static LineTimingStart Start(string methodName)
        {
            RequireMainThread();
            if (LineClock.Times != null)
            {
                return LineTimingStart.Refused("Another measurement of source lines is running. Wait until it has ended.");
            }

            ScriptFiles files = new ScriptFiles();
            NamedMethods named = NamedMethods.Find(methodName, files.FindTypes());
            if (named.Refusal != null)
            {
                return LineTimingStart.Refused(named.Refusal);
            }

            using RunningCodeSymbols symbols = new RunningCodeSymbols(files);
            MeasuredCode code = MeasuredCode.Find(named.Overloads, symbols, files);
            List<MeasuredMethod> methods = new List<MeasuredMethod>();
            List<string> reasonsAgainstNamed = new List<string>(code.ReasonsAgainstNamed);

            // The used methods first: a method that is rebuilt after them cannot have them built into it.
            foreach (MeasuredMethod method in code.Methods.Reverse())
            {
                string reason = LineClockInjection.Add(method);
                if (reason == null)
                {
                    methods.Add(method);
                }
                else if (method.IsNamed)
                {
                    reasonsAgainstNamed.Add(reason);
                }
            }

            StatementTimes times = new StatementTimes(code.SlotCount);
            LineTimingSession session = new LineTimingSession(named, methods, reasonsAgainstNamed, files, times);
            if (!methods.Any(method => method.IsNamed))
            {
                session.Dispose();
                return LineTimingStart.Refused($"{named.DisplayName} cannot be measured: {reasonsAgainstNamed[0]}.");
            }

            LineClock.Times = times;
            return LineTimingStart.Running(session);
        }

        /// <summary>
        /// Ends the measurement and returns what it saw. Call it once, on the main thread.
        /// </summary>
        public LineTimingReport Stop()
        {
            if (_hasEnded)
            {
                throw new InvalidOperationException("This measurement has already ended.");
            }

            Dispose();
            LineClockCost cost = LineClockCost.Measure();
            MeasuredSource source = new MeasuredSource(_files);
            return new LineTimingReport(
                _named.DisplayName,
                _times.Calls,
                MeasuredLines.GetTotalMilliseconds(_times, cost),
                MeasuredLines.Find(_methods, _times, cost, source),
                MeasurementNotes.Write(_named.Overloads, _reasonsAgainstNamed, _methods, _times, source));
        }

        /// <summary>
        /// Ends the measurement without a report. Does nothing after Stop.
        /// </summary>
        public void Dispose()
        {
            RequireMainThread();
            if (_hasEnded)
            {
                return;
            }

            _hasEnded = true;
            LineClock.Times = null;
            foreach (MeasuredMethod method in _methods)
            {
                method.CheckForReload();
                LineClockInjection.Remove(method);
            }
        }

        private static void RequireMainThread()
        {
            if (!MainThreadSwitcher.IsMainThread)
            {
                throw new InvalidOperationException("Source lines can only be measured from the main thread.");
            }
        }
    }
}
