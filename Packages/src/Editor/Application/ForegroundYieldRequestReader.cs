using System;
using Newtonsoft.Json.Linq;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Application
{
    /// <summary>
    /// Reads whether a tool request gives way to a later snippet, which decides who may enter the
    /// execution slot before the tool has parsed its own parameters.
    /// </summary>
    internal static class ForegroundYieldRequestReader
    {
        private const string YieldToForegroundRequestsParamName = "YieldToForegroundRequests";

        internal static bool YieldsToForeground(string toolName, JToken paramsToken)
        {
            if (toolName != UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE
                || paramsToken is not JObject paramsObject)
            {
                return false;
            }

            JToken value = paramsObject.GetValue(
                YieldToForegroundRequestsParamName,
                StringComparison.OrdinalIgnoreCase);
            return value?.Type == JTokenType.Boolean && value.Value<bool>();
        }
    }
}
