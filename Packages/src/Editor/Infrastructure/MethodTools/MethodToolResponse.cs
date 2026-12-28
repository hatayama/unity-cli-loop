using Newtonsoft.Json.Linq;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// The answer of a tool written as one method.
    /// </summary>
    internal sealed class MethodToolResponse : UnityCliLoopToolResponse
    {
        internal MethodToolResponse(JToken result, string resultOmitted)
        {
            Result = result;
            ResultOmitted = resultOmitted;
        }

        /// <summary>
        /// The returned value. Not in the answer of a method that returns nothing.
        /// </summary>
        public JToken Result { get; }

        /// <summary>
        /// What was left out of a large value. Not in the answer when nothing was.
        /// </summary>
        public string ResultOmitted { get; }

        public bool ShouldSerializeResult()
        {
            return Result != null;
        }

        public bool ShouldSerializeResultOmitted()
        {
            return ResultOmitted != null;
        }
    }
}
