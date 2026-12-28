using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// One running measurement of how long each source line of a method takes on the main thread, including the lines of
    /// the project methods it calls. It works on the running game, without a compile or a domain reload.
    /// The measured code goes back to normal when the measurement is stopped or disposed.
    /// </summary>
    public sealed class LineTimingSession : IDisposable
    {
        /// <summary>
        /// Starts measuring a method named as <c>Type.Method</c>, with the namespace and the outer types when the short name is
        /// not unique. Overloads are measured together; a coroutine or async method is measured in the code it runs.
        /// Only one measurement can run at a time. Call it on the main thread.
        /// </summary>
        public static LineTimingStart Start(string methodName)
        {
            throw new NotImplementedException();
        }

        /// <summary>
        /// Ends the measurement and returns what it saw. Call it once, on the main thread.
        /// </summary>
        public LineTimingReport Stop()
        {
            throw new NotImplementedException();
        }

        /// <summary>
        /// Ends the measurement without a report. Does nothing after Stop.
        /// </summary>
        public void Dispose()
        {
            throw new NotImplementedException();
        }
    }
}
