using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the memory of the Profiler can be watched on this version of Unity.
    /// </summary>
    public class ProfilerMemoryWatchTests
    {
        /// <summary>
        /// Verifies Unity has the counter, which the watch asserts, and that it does not call a recording full that has not
        /// begun.
        /// </summary>
        [Test]
        public void IsFull_BeforeAnythingIsRecorded_IsFalse()
        {
            using ProfilerMemoryWatch watch = new ProfilerMemoryWatch();

            Assert.That(watch.IsFull, Is.False);
        }

        /// <summary>
        /// Verifies the limit leaves most of the memory to the rest of the machine, also on a small one.
        /// </summary>
        [TestCase(8 * 1024, 2L * 1024)]
        [TestCase(16 * 1024, 4L * 1024)]
        [TestCase(128 * 1024, 4L * 1024)]
        public void FindLimit_IsAQuarterOfTheMemoryAndNeverMoreThanFourGigabytes(int systemMegabytes, long expectedMegabytes)
        {
            Assert.That(ProfilerMemoryWatch.FindLimit(systemMegabytes), Is.EqualTo(expectedMegabytes * 1024 * 1024));
        }
    }
}
