using System;
using System.Collections.Generic;

using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Decides from the times of the Editor's updates whether they come often enough for a frame rate.
    /// It keeps pace as soon as some run of consecutive updates was fast enough, and does not when none was within the
    /// time limit. A single slow moment, such as the encoder's first frame, therefore does not decide.
    /// </summary>
    internal sealed class RecordingPaceMeter
    {
        // Between what was measured on real Editors behind other windows: one that is woken once per frame reaches 97 to
        // 98 percent of the frame rate, one that Unity slows down about 10 updates a second.
        private const double RequiredShareOfFrameRate = 0.85;

        // The run is long enough that the few quick updates right after a command do not make a slow Editor look fast,
        // and short enough that a fast one is recognized at once.
        private const double RunSeconds = 0.7;
        private const int MaxIntervalsPerRun = 10;

        // The first frames of a recording were seen to take up to this long once after Unity started.
        private const double SlowMomentSeconds = 0.6;

        private readonly Queue<double> _updateSeconds = new Queue<double>();
        private readonly int _intervalsPerRun;
        private readonly double _longestFastRunSeconds;
        private readonly double _limitSeconds;

        internal RecordingPaceMeter(int frameRate, double startSeconds)
        {
            Debug.Assert(frameRate > 0, "frameRate must be positive");

            _intervalsPerRun = Math.Min(MaxIntervalsPerRun, Math.Max(1, (int)(frameRate * RunSeconds)));
            _longestFastRunSeconds = _intervalsPerRun / (frameRate * RequiredShareOfFrameRate);
            _limitSeconds = startSeconds + 1.0 / frameRate + _longestFastRunSeconds + SlowMomentSeconds;
        }

        /// <summary>
        /// Whether the updates keep the frame rate; null until that is decided.
        /// </summary>
        internal bool? KeepsPace { get; private set; }

        internal void Observe(double updateSeconds)
        {
            Debug.Assert(KeepsPace == null, "Observe must not be called after the decision");

            _updateSeconds.Enqueue(updateSeconds);
            if (_updateSeconds.Count > _intervalsPerRun)
            {
                double runSeconds = updateSeconds - _updateSeconds.Dequeue();
                if (runSeconds <= _longestFastRunSeconds)
                {
                    KeepsPace = true;
                    return;
                }
            }

            if (updateSeconds >= _limitSeconds)
            {
                KeepsPace = false;
            }
        }
    }
}
