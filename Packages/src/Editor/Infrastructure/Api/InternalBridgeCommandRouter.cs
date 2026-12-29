using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.Application;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// Routes CLI-only bridge commands that must not appear in the extension-facing tool registry.
    /// </summary>
    internal static class InternalBridgeCommandRouter
    {
        public static bool IsInternalCommand(string methodName)
        {
            return methodName == UnityCliLoopConstants.COMMAND_NAME_GET_VERSION ||
                   methodName == UnityCliLoopConstants.COMMAND_NAME_GET_COMPILE_STATUS ||
                   methodName == UnityCliLoopConstants.COMMAND_NAME_GET_RUN_TESTS_STATUS ||
                   methodName == UnityCliLoopConstants.COMMAND_NAME_GET_PAUSE_POINT_STATUS ||
                   methodName == UnityCliLoopConstants.COMMAND_NAME_CLEAR_PAUSE_POINT_STATUS ||
                   methodName == UnityCliLoopConstants.COMMAND_NAME_EXTEND_PAUSE_POINT_STATUS ||
                   methodName == UnityCliLoopConstants.COMMAND_NAME_SET_CODE_OPTIMIZATION_DEBUG ||
                   methodName == UnityCliLoopConstants.COMMAND_NAME_SET_CODE_OPTIMIZATION_DEBUG_STARTUP ||
                   methodName == UnityCliLoopConstants.COMMAND_NAME_GET_TOOL_DETAILS ||
                   methodName == UnityCliLoopConstants.COMMAND_NAME_GET_SCRIPT_ASSEMBLIES ||
                   methodName == UnityCliLoopConstants.COMMAND_NAME_QUIT_EDITOR;
        }

        public static UnityCliLoopToolResponse Execute(
            string methodName,
            JToken paramsToken,
            UnityCliLoopToolRegistrarService toolRegistrarService)
        {
            Debug.Assert(IsInternalCommand(methodName), $"Unknown internal bridge command: {methodName}");
            Debug.Assert(toolRegistrarService != null, "toolRegistrarService must not be null");

            if (methodName == UnityCliLoopConstants.COMMAND_NAME_GET_VERSION)
            {
                return GetVersionBridgeCommand.Execute();
            }

            if (methodName == UnityCliLoopConstants.COMMAND_NAME_GET_TOOL_DETAILS)
            {
                return GetToolDetailsBridgeCommand.Execute(paramsToken, toolRegistrarService);
            }

            if (methodName == UnityCliLoopConstants.COMMAND_NAME_GET_COMPILE_STATUS)
            {
                return CompileStatusBridgeCommand.Execute(paramsToken);
            }

            if (methodName == UnityCliLoopConstants.COMMAND_NAME_GET_RUN_TESTS_STATUS)
            {
                return RunTestsStatusBridgeCommand.Execute(paramsToken);
            }

            if (methodName == UnityCliLoopConstants.COMMAND_NAME_GET_PAUSE_POINT_STATUS)
            {
                if (PausePointStatusBridgeCommand.IsListRequest(paramsToken))
                {
                    return PausePointStatusBridgeCommand.ExecuteList();
                }

                return PausePointStatusBridgeCommand.Execute(paramsToken);
            }

            if (methodName == UnityCliLoopConstants.COMMAND_NAME_CLEAR_PAUSE_POINT_STATUS)
            {
                return PausePointStatusBridgeCommand.Clear(paramsToken);
            }

            if (methodName == UnityCliLoopConstants.COMMAND_NAME_EXTEND_PAUSE_POINT_STATUS)
            {
                return PausePointStatusBridgeCommand.Extend(paramsToken);
            }

            if (methodName == UnityCliLoopConstants.COMMAND_NAME_SET_CODE_OPTIMIZATION_DEBUG)
            {
                return SetCodeOptimizationDebugBridgeCommand.Execute();
            }

            if (methodName == UnityCliLoopConstants.COMMAND_NAME_SET_CODE_OPTIMIZATION_DEBUG_STARTUP)
            {
                return SetCodeOptimizationDebugStartupBridgeCommand.Execute();
            }

            if (methodName == UnityCliLoopConstants.COMMAND_NAME_GET_SCRIPT_ASSEMBLIES)
            {
                return GetScriptAssembliesBridgeCommand.Execute(paramsToken);
            }

            if (methodName == UnityCliLoopConstants.COMMAND_NAME_QUIT_EDITOR)
            {
                return QuitEditorBridgeCommand.Execute();
            }

            throw new ArgumentException($"Unknown internal bridge command: {methodName}", nameof(methodName));
        }
    }
}
