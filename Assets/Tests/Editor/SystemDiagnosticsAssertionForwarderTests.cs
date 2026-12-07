using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Test fixture that verifies failed System.Diagnostics assertions reach the Unity Console, which is what makes the
    /// assertions of engine-free assemblies able to fail a test.
    /// </summary>
    public sealed class SystemDiagnosticsAssertionForwarderTests
    {
        /// <summary>
        /// Verifies that a failed assertion is logged as an assertion with its message unchanged.
        /// </summary>
        [Test]
        public void Assert_WhenConditionIsFalse_LogsTheMessageAsAnAssertion()
        {
            LogAssert.Expect(LogType.Assert, "value must be positive");

            System.Diagnostics.Debug.Assert(false, "value must be positive");
        }

        /// <summary>
        /// Verifies that a failed assertion without a message still leaves a log entry that names what happened.
        /// </summary>
        [Test]
        public void Assert_WhenConditionIsFalseWithoutMessage_LogsAssertionFailed()
        {
            LogAssert.Expect(LogType.Assert, "Assertion failed");

            System.Diagnostics.Debug.Assert(false);
        }

        /// <summary>
        /// Verifies that the detail message of a failed assertion is logged below its message.
        /// </summary>
        [Test]
        public void Assert_WhenConditionIsFalseWithDetail_LogsTheDetailBelowTheMessage()
        {
            LogAssert.Expect(LogType.Assert, "value must be positive\nvalue was -1");

            System.Diagnostics.Debug.Assert(false, "value must be positive", "value was -1");
        }

        /// <summary>
        /// Verifies that an assertion that holds logs nothing.
        /// </summary>
        [Test]
        public void Assert_WhenConditionIsTrue_LogsNothing()
        {
            System.Diagnostics.Debug.Assert(true, "value must be positive");

            LogAssert.NoUnexpectedReceived();
        }
    }
}
