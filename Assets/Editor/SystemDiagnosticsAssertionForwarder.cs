using System.Diagnostics;
using UnityEditor;

namespace io.github.hatayama.UnityCliLoop.Dev
{
    /// <summary>
    /// Logs failed System.Diagnostics assertions to the Unity Console, so that they fail the running test as
    /// UnityEngine.Debug.Assert does.
    /// </summary>
    /// <remarks>
    /// Engine-free assemblies and sources that are also built without Unity have to assert with System.Diagnostics.Debug,
    /// and the trace listener Unity starts with drops those failures. This stays in the development project because trace
    /// listeners are shared by the whole Editor: in the package it would also report the assertions of the user's own code.
    /// </remarks>
    internal sealed class SystemDiagnosticsAssertionForwarder : TraceListener
    {
        private const string MessageWithoutText = "Assertion failed";

        [InitializeOnLoadMethod]
        private static void Register()
        {
            Trace.Listeners.Add(new SystemDiagnosticsAssertionForwarder());
        }

        public override void Fail(string message, string detailMessage)
        {
            string text = string.IsNullOrEmpty(message) ? MessageWithoutText : message;
            UnityEngine.Debug.LogAssertion(string.IsNullOrEmpty(detailMessage) ? text : text + "\n" + detailMessage);
        }

        // Trace output is not a failure, and logging it would add Console entries that tests do not expect.
        public override void Write(string message)
        {
        }

        public override void WriteLine(string message)
        {
        }
    }
}
