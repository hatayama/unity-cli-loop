using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies which update rates are enough for a recording's frame rate, with simulated Editors.
    /// </summary>
    public class RecordingPaceMeterTests
    {
        private const double StartSeconds = 100.0;

        // Where the first update falls after the start, as a share of the time between two updates.
        private static readonly double[] FirstUpdatePhases = { 0.0, 0.5, 1.0 };

        // Verifies an Editor that is woken once per frame, which reaches 97 percent of the frame rate, keeps every frame
        // rate a recording accepts, whenever its first update comes.
        [Test]
        public void Observe_WhenTheEditorIsWokenOncePerFrame_KeepsPaceAtAnyFrameRate(
            [NUnit.Framework.Range(1, 60)] int frameRate, [ValueSource(nameof(FirstUpdatePhases))] double firstUpdatePhase)
        {
            double updateInterval = 1.0 / (frameRate * 0.97);

            Decision decision = Simulate(frameRate, updateInterval, firstUpdatePhase * updateInterval, 0);

            Assert.That(decision.KeepsPace, Is.True);
        }

        // Verifies an Editor that Unity slows down to 10 updates a second is too slow for 15 fps and more, also when a
        // command makes it run two quick updates first, and that this takes at most a second and a half.
        [Test]
        public void Observe_WhenTheEditorUpdatesTenTimesASecond_DoesNotKeepPace(
            [Values(15, 20, 30, 60)] int frameRate,
            [ValueSource(nameof(FirstUpdatePhases))] double firstUpdatePhase,
            [Values(0, 2)] int quickUpdates)
        {
            Decision decision = Simulate(frameRate, 0.1, firstUpdatePhase * 0.1, quickUpdates);

            Assert.That(decision.KeepsPace, Is.False);
            Assert.That(decision.ElapsedSeconds, Is.LessThanOrEqualTo(1.6));
        }

        // Verifies the same slowed Editor is fast enough for 10 fps and less.
        [Test]
        public void Observe_WhenTheEditorUpdatesTenTimesASecond_KeepsPaceAtLowFrameRates(
            [Values(1, 5, 10)] int frameRate)
        {
            Assert.That(Simulate(frameRate, 0.1, 0.1, 0).KeepsPace, Is.True);
        }

        // Verifies two more rates measured on real Editors: 19 updates a second is too slow for 30 fps, and half of 60 fps
        // is too slow for 60 fps.
        [TestCase(30, 19.0)]
        [TestCase(60, 29.5)]
        public void Observe_WhenTheEditorReachesAboutHalfTheFrameRate_DoesNotKeepPace(
            int frameRate, double updatesPerSecond)
        {
            Assert.That(Simulate(frameRate, 1.0 / updatesPerSecond, 0.0, 0).KeepsPace, Is.False);
        }

        // Verifies one slow moment at the start is not taken for a slow Editor.
        [Test]
        public void Observe_WhenTheFirstUpdateComesLate_StillKeepsPace([Values(15, 30, 60)] int frameRate)
        {
            Assert.That(Simulate(frameRate, 1.0 / (frameRate * 0.97), 0.6, 0).KeepsPace, Is.True);
        }

        // Verifies an Editor at full speed is recognized within a few hundredths of a second.
        [Test]
        public void Observe_WhenTheEditorRunsAtFullSpeed_DecidesAtOnce()
        {
            Decision decision = Simulate(30, 1.0 / 800.0, 0.0, 0);

            Assert.That(decision.KeepsPace, Is.True);
            Assert.That(decision.ElapsedSeconds, Is.LessThan(0.05));
        }

        private static Decision Simulate(
            int frameRate, double updateInterval, double firstUpdateSeconds, int quickUpdates)
        {
            RecordingPaceMeter meter = new RecordingPaceMeter(frameRate, StartSeconds);
            double elapsedSeconds = firstUpdateSeconds;
            for (int update = 0; update < 10000; update++)
            {
                meter.Observe(StartSeconds + elapsedSeconds);
                if (meter.KeepsPace.HasValue)
                {
                    return new Decision(meter.KeepsPace.Value, elapsedSeconds);
                }

                elapsedSeconds += update < quickUpdates ? 0.001 : updateInterval;
            }

            Assert.Fail("The meter never decided.");
            return default;
        }

        private readonly struct Decision
        {
            internal Decision(bool keepsPace, double elapsedSeconds)
            {
                KeepsPace = keepsPace;
                ElapsedSeconds = elapsedSeconds;
            }

            internal bool KeepsPace { get; }

            internal double ElapsedSeconds { get; }
        }
    }
}
