using Newtonsoft.Json;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.Infrastructure;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies how a request of the CLI is read.
    /// </summary>
    public sealed class UloopEnvelopeTests
    {
        /// <summary>
        /// Verifies a text that looks like a date reaches the tool as it was typed, not as a date written anew.
        /// </summary>
        [Test]
        public void ParseJsonRpcRequest_WithTextThatLooksLikeADate_KeepsTheText()
        {
            JsonRpcRequest request = UloopEnvelope.ParseJsonRpcRequest(
                "{\"jsonrpc\":\"2.0\",\"method\":\"echo\",\"params\":{\"Text\":\"2024-01-02T03:04:05Z\"},\"id\":1}");

            Assert.That((string)request.Params["Text"], Is.EqualTo("2024-01-02T03:04:05Z"));
        }

        /// <summary>
        /// Verifies a request that goes on after its end, or is no object, is refused.
        /// </summary>
        [TestCase("{\"method\":\"echo\",\"id\":1} {")]
        [TestCase("[1]")]
        [TestCase("null")]
        public void ParseJsonRpcRequest_WhenItIsNotOneObject_Refuses(string json)
        {
            Assert.Throws<JsonReaderException>(() => UloopEnvelope.ParseJsonRpcRequest(json));
        }
    }
}
