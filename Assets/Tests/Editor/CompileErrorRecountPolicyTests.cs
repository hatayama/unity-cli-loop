using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.Infrastructure;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies when the cached compile error count is read again from the Console.
    /// </summary>
    [TestFixture]
    public sealed class CompileErrorRecountPolicyTests
    {
        /// <summary>
        /// What: the count is read again when a compile ends or the failure flag changes, and not on other frames.
        /// </summary>
        [TestCase(true, false, false, false, true, TestName = "A compile ended")]
        [TestCase(false, false, false, true, true, TestName = "The failure flag turned on")]
        [TestCase(false, false, true, false, true, TestName = "The failure flag turned off")]
        [TestCase(false, false, true, true, false, TestName = "Nothing changed while failed")]
        [TestCase(false, true, false, false, false, TestName = "A compile started")]
        [TestCase(true, true, true, true, false, TestName = "Still compiling")]
        public void ShouldRecount_OnlyWhenTheCompileResultCanHaveChanged(
            bool wasCompiling, bool isCompiling, bool wasFailed, bool isFailed, bool expected)
        {
            Assert.That(
                CompileErrorRecountPolicy.ShouldRecount(wasCompiling, isCompiling, wasFailed, isFailed),
                Is.EqualTo(expected));
        }
    }
}
