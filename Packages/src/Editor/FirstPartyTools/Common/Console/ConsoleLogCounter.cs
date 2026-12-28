using System.Threading;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Counts the logs Unity reports to its handlers in this Editor session, across domain reloads.
    /// </summary>
    internal sealed class ConsoleLogCounter
    {
        private const string CountKey = "io.github.hatayama.uloopmcp.console.reportedLogCount";
        private const int NotStarted = -1;

        private int _count = NotStarted;

        /// <summary>
        /// Goes on with the count of the previous domain, when that one had started to count.
        /// </summary>
        internal void ResumeAfterDomainReload()
        {
            int count = SessionState.GetInt(CountKey, NotStarted);
            if (count != NotStarted)
            {
                StartFrom(count);
            }
        }

        /// <summary>
        /// Returns the logs reported since the first call in this Editor session.
        /// </summary>
        internal int GetCount()
        {
            // Why not from the start of the Editor on: with a handler every log takes longer and leaves more garbage, which
            // someone who never reads logs with uloop would pay for as well.
            if (_count == NotStarted)
            {
                StartFrom(0);
            }

            return Volatile.Read(ref _count);
        }

        private void StartFrom(int count)
        {
            _count = count;
            Listen();
            EditorApplication.playModeStateChanged += ListenAgainAfterPlayMode;
            AssemblyReloadEvents.beforeAssemblyReload += SaveForNextDomain;
        }

        // Unity stops calling log handlers when Play Mode ends, although they stay subscribed. It goes on with the next
        // subscription.
        private void ListenAgainAfterPlayMode(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                Listen();
            }
        }

        private void Listen()
        {
            Application.logMessageReceivedThreaded -= CountLog;
            Application.logMessageReceivedThreaded += CountLog;
        }

        private void SaveForNextDomain()
        {
            SessionState.SetInt(CountKey, GetCount());
        }

        private void CountLog(string message, string stackTrace, LogType type)
        {
            Interlocked.Increment(ref _count);
        }
    }
}
