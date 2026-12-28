using System;
using System.Collections.Generic;
using System.Linq;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Owns the one running measurement and ends it when nobody else does: at the limits of time and memory, when Play Mode
    /// ends, and before a domain reload. A finished answer waits in the store until it is taken.
    /// </summary>
    internal sealed class ProfileSessionHost
    {
        /// <summary>The longest measurement in seconds.</summary>
        internal const int MostSeconds = 60;

        private readonly IProfileEditor _editor;
        private readonly IProfileAnswerStore _answers;
        private Session _session;

        internal ProfileSessionHost(IProfileEditor editor, IProfileAnswerStore answers)
        {
            _editor = editor ?? throw new ArgumentNullException(nameof(editor));
            _answers = answers ?? throw new ArgumentNullException(nameof(answers));
        }

        /// <summary>Whether a measurement runs, or has ended and its answer is not written yet.</summary>
        internal bool IsBusy => _session != null;

        /// <summary>
        /// Starts a measurement. <paramref name="startRecording"/> runs after the Editor is kept awake; what it returns is
        /// owned by the host.
        /// </summary>
        internal void Start(Func<IProfileRecording> startRecording)
        {
            if (startRecording == null)
            {
                throw new ArgumentNullException(nameof(startRecording));
            }

            if (IsBusy)
            {
                throw new InvalidOperationException("A measurement is already running.");
            }

            _answers.Clear();
            IDisposable awake = _editor.KeepAwake();
            IProfileRecording recording = null;
            try
            {
                recording = startRecording();
                _session = new Session(recording, awake, _editor.Seconds, _editor.ReadPausePointHits());
            }
            finally
            {
                if (_session == null)
                {
                    awake.Dispose();
                    recording?.Dispose();
                }
            }
        }

        /// <summary>
        /// Ends the running measurement. The answer is in the store once the host is not busy any more. Does nothing when
        /// none runs or it has ended already.
        /// </summary>
        internal void End(ProfileEndReason reason)
        {
            if (_session == null || _session.EndReason.HasValue)
            {
                return;
            }

            _session.EndReason = reason;
            _session.MeasuredSeconds = _editor.Seconds - _session.StartSeconds;
            _session.Awake.Dispose();
            try
            {
                _session.Recording.End();
            }
            catch
            {
                Abandon();
                throw;
            }
        }

        /// <summary>
        /// Ends the running measurement without an answer.
        /// </summary>
        internal void Abandon()
        {
            Session session = _session;
            _session = null;
            session?.Awake.Dispose();
            session?.Recording.Dispose();
        }

        internal void OnEditorUpdate()
        {
            if (_session == null)
            {
                return;
            }

            if (!_session.EndReason.HasValue)
            {
                _session.WasPaused |= _editor.IsPaused;
                ProfileEndReason? limit = FindReachedLimit(_session);
                if (!limit.HasValue)
                {
                    return;
                }

                End(limit.Value);
            }

            if (_session.Recording.IsSettled())
            {
                Finish();
            }
        }

        internal void OnPlayModeExit()
        {
            End(ProfileEndReason.PlayModeExit);
        }

        /// <summary>
        /// Ends the measurement and writes its answer at once, because nothing of it survives what follows.
        /// </summary>
        internal void OnDomainEnd(ProfileEndReason reason)
        {
            if (_session == null)
            {
                return;
            }

            End(reason);
            Finish();
        }

        private ProfileEndReason? FindReachedLimit(Session session)
        {
            if (_editor.Seconds - session.StartSeconds >= MostSeconds)
            {
                return ProfileEndReason.TimeLimit;
            }

            return session.Recording.IsFull ? ProfileEndReason.MemoryLimit : (ProfileEndReason?)null;
        }

        private void Finish()
        {
            Session session = _session;
            try
            {
                bool isWhole = session.EndReason != ProfileEndReason.Interrupted;
                _answers.Save(session.Recording.WriteAnswer(session.MeasuredSeconds, WriteNotes(session), isWhole));
            }
            finally
            {
                Abandon();
            }
        }

        private List<string> WriteNotes(Session session)
        {
            List<string> notes = new List<string>();
            string hitPausePoint = FindHitPausePoint(session.PausePointHits);
            if (hitPausePoint != null)
            {
                notes.Add($"Pause point '{hitPausePoint}' was hit during the measurement, and a hit takes time itself.");
            }

            if (session.WasPaused || _editor.IsPaused)
            {
                notes.Add("Play Mode was paused during part of it.");
            }

            string end = DescribeEnd(session.EndReason);
            if (end != null)
            {
                notes.Add(end);
            }

            return notes;
        }

        private string FindHitPausePoint(IReadOnlyDictionary<string, int> hitsBefore)
        {
            return _editor.ReadPausePointHits()
                .Where(hits => hits.Value > (hitsBefore.TryGetValue(hits.Key, out int before) ? before : 0))
                .Select(hits => hits.Key)
                .FirstOrDefault();
        }

        private static string DescribeEnd(ProfileEndReason? reason)
        {
            switch (reason)
            {
                case ProfileEndReason.TimeLimit:
                    return $"The measurement ended by itself after {MostSeconds} s, the longest one possible.";
                case ProfileEndReason.MemoryLimit:
                    return "The measurement ended by itself, because a longer one would have taken too much memory.";
                case ProfileEndReason.PlayModeExit:
                    return "Play Mode ended, and the measurement with it.";
                case ProfileEndReason.ScriptReload:
                    return "The scripts were compiled and reloaded, which ended the measurement.";
                default:
                    return null;
            }
        }

        private sealed class Session
        {
            internal Session(
                IProfileRecording recording,
                IDisposable awake,
                double startSeconds,
                IReadOnlyDictionary<string, int> pausePointHits)
            {
                Recording = recording ?? throw new ArgumentNullException(nameof(recording));
                Awake = awake;
                StartSeconds = startSeconds;
                PausePointHits = pausePointHits;
            }

            internal IProfileRecording Recording { get; }

            internal IDisposable Awake { get; }

            internal double StartSeconds { get; }

            internal IReadOnlyDictionary<string, int> PausePointHits { get; }

            internal ProfileEndReason? EndReason { get; set; }

            internal double MeasuredSeconds { get; set; }

            internal bool WasPaused { get; set; }
        }
    }
}
