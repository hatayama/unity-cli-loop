using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

using io.github.hatayama.UnityCliLoop.Application;
using io.github.hatayama.UnityCliLoop.CompositionRoot;
using io.github.hatayama.UnityCliLoop.Domain;
using io.github.hatayama.UnityCliLoop.Infrastructure;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Verifies the JSON-RPC CLI compatibility gate before Unity tool execution.
    /// </summary>
    public class JsonRpcRequestProcessorCliVersionGateTests
    {
        [Test]
        public async Task ProcessRequest_WhenProtocolVersionMatches_AllowsRequest()
        {
            // Verifies CLI clients that speak the required IPC protocol can execute bridge commands.
            JsonRpcRequestProcessor processor = CreateProcessor(CreateRegistrarService());

            string response = await processor.ProcessRequest(
                BuildGetVersionRequest(CliConstants.REQUIRED_CLI_PROTOCOL_VERSION),
                CancellationToken.None);
            JObject parsed = JObject.Parse(response);

            Assert.That(parsed["error"], Is.Null);
            Assert.That(parsed["result"], Is.Not.Null);
            Assert.That(parsed["result"]?["UnityVersion"]?.ToString(), Is.Not.Null.And.Not.Empty);
            Assert.That(parsed["result"]?["unityVersion"], Is.Null);
        }

        [Test]
        public async Task ProcessRequest_WhenProtocolVersionIsNewer_ReturnsCliProtocolMismatchError()
        {
            // Verifies future protocol clients are rejected because IPC compatibility is exact-match.
            JsonRpcRequestProcessor processor = CreateProcessor(CreateRegistrarService());

            string response = await processor.ProcessRequest(
                BuildGetVersionRequest(CliConstants.REQUIRED_CLI_PROTOCOL_VERSION + 1),
                CancellationToken.None);
            JObject error = ParseError(response);
            JObject data = ParseErrorData(response);

            Assert.That(error["message"]?.ToString(), Does.Contain("does not match"));
            Assert.That(data["type"]?.ToString(), Is.EqualTo("cli_update_required"));
            Assert.That(
                data["currentProtocolVersion"]?.ToObject<int>(),
                Is.EqualTo(CliConstants.REQUIRED_CLI_PROTOCOL_VERSION + 1));
            Assert.That(
                data["requiredProtocolVersion"]?.ToObject<int>(),
                Is.EqualTo(CliConstants.REQUIRED_CLI_PROTOCOL_VERSION));
            Assert.That(data["updateCommand"], Is.Null);
        }

        [Test]
        public async Task ProcessRequest_WhenProtocolVersionIsTooOld_ReturnsCliUpdateRequiredError()
        {
            // Verifies CLIs on an older IPC protocol receive CLI update instructions before any tool runs.
            JsonRpcRequestProcessor processor = CreateProcessor(CreateRegistrarService());

            string response = await processor.ProcessRequest(
                BuildGetVersionRequest(CliConstants.REQUIRED_CLI_PROTOCOL_VERSION - 1),
                CancellationToken.None);
            JObject data = ParseErrorData(response);

            Assert.That(data["type"]?.ToString(), Is.EqualTo("cli_update_required"));
            Assert.That(
                data["currentProtocolVersion"]?.ToObject<int>(),
                Is.EqualTo(CliConstants.REQUIRED_CLI_PROTOCOL_VERSION - 1));
            Assert.That(
                data["requiredProtocolVersion"]?.ToObject<int>(),
                Is.EqualTo(CliConstants.REQUIRED_CLI_PROTOCOL_VERSION));
            Assert.That(data["updateCommand"]?.ToString(), Is.EqualTo(ExpectedCliUpdateCommand()));
            Assert.That(data["retryableAfterUpdate"]?.ToObject<bool>(), Is.True);
        }

        [Test]
        public async Task ProcessRequest_WhenClientNegotiatesHeartbeat_WritesAcceptedHandshakeShape()
        {
            // Verifies the request metadata drives the accepted response and heartbeat frame contract.
            string acceptedResponse = null;
            RequestHeartbeat requestHeartbeat = null;
            JsonRpcRequestProcessor processor = CreateProcessor(CreateRegistrarService());

            string response = await processor.ProcessRequestWithEarlyResponseAsync(
                BuildHeartbeatNegotiatedToolRequest(UnityCliLoopConstants.COMMAND_NAME_GET_VERSION, 1),
                CancellationToken.None,
                (earlyResponse, _, heartbeatOfRequest) =>
                {
                    acceptedResponse = earlyResponse;
                    requestHeartbeat = heartbeatOfRequest;
                    return Task.CompletedTask;
                });
            JObject parsed = JObject.Parse(response);
            JObject accepted = JObject.Parse(acceptedResponse);
            JObject heartbeat = JObject.Parse(requestHeartbeat.CreateFrame());

            Assert.That(parsed["error"], Is.Null);
            Assert.That(accepted["uloop"]?["phase"]?.ToString(), Is.EqualTo(JsonRpcResponsePhases.Accepted));
            Assert.That(
                accepted["uloop"]?["heartbeatIntervalSeconds"]?.ToObject<int>(),
                Is.EqualTo(UnityCliLoopServerConfig.HEARTBEAT_INTERVAL_SECONDS));
            Assert.That(heartbeat["uloop"]?["phase"]?.ToString(), Is.EqualTo(JsonRpcResponsePhases.Heartbeat));
            Assert.That(heartbeat["uloop"]?["mainThreadStallSeconds"]?.Type, Is.EqualTo(JTokenType.Float));
        }

        [Test]
        public async Task ProcessRequest_WhenDispatchAckFlagIsNotBoolean_DoesNotWriteAcceptedHandshake()
        {
            // Verifies metadata feature flags are strict booleans and malformed values fail closed.
            string acceptedResponse = null;
            JsonRpcRequestProcessor processor = CreateProcessor(CreateRegistrarService());

            string response = await processor.ProcessRequestWithEarlyResponseAsync(
                BuildToolRequestWithMetadata(
                    UnityCliLoopConstants.COMMAND_NAME_GET_VERSION,
                    1,
                    "\"acceptsDispatchAck\":\"true\""),
                CancellationToken.None,
                (earlyResponse, _, _) =>
                {
                    acceptedResponse = earlyResponse;
                    return Task.CompletedTask;
                });
            JObject parsed = JObject.Parse(response);

            Assert.That(parsed["error"], Is.Null);
            Assert.That(acceptedResponse, Is.Null);
        }

        [Test]
        public async Task ProcessRequest_WhenHeartbeatFlagIsNotBoolean_DoesNotNegotiateHeartbeat()
        {
            // Verifies malformed heartbeat metadata is treated as unsupported without failing the request.
            string acceptedResponse = null;
            RequestHeartbeat requestHeartbeat = new RequestHeartbeat(0, new ToolCodeEntrySignal(), () => 0, () => 0, () => { });
            JsonRpcRequestProcessor processor = CreateProcessor(CreateRegistrarService());

            string response = await processor.ProcessRequestWithEarlyResponseAsync(
                BuildToolRequestWithMetadata(
                    UnityCliLoopConstants.COMMAND_NAME_GET_VERSION,
                    1,
                    "\"acceptsDispatchAck\":true,\"acceptsHeartbeat\":\"true\""),
                CancellationToken.None,
                (earlyResponse, _, heartbeatOfRequest) =>
                {
                    acceptedResponse = earlyResponse;
                    requestHeartbeat = heartbeatOfRequest;
                    return Task.CompletedTask;
                });
            JObject parsed = JObject.Parse(response);
            JObject accepted = JObject.Parse(acceptedResponse);

            Assert.That(parsed["error"], Is.Null);
            Assert.That(accepted["uloop"]?["phase"]?.ToString(), Is.EqualTo(JsonRpcResponsePhases.Accepted));
            Assert.That(accepted["uloop"]?["heartbeatIntervalSeconds"], Is.Null);
            Assert.That(requestHeartbeat, Is.Null);
        }

        [Test]
        public async Task ProcessRequest_WhenCliMetadataIsMissing_ReturnsCliUpdateRequiredError()
        {
            // Verifies legacy clients without metadata are stopped with upgrade instructions.
            JsonRpcRequestProcessor processor = CreateProcessor(CreateRegistrarService());

            string response = await processor.ProcessRequest(
                "{\"jsonrpc\":\"2.0\",\"method\":\"get-version\",\"params\":{},\"id\":1}",
                CancellationToken.None);
            JObject data = ParseErrorData(response);

            Assert.That(data["type"]?.ToString(), Is.EqualTo("cli_update_required"));
            Assert.That(data["currentProtocolVersion"]?.Type, Is.EqualTo(JTokenType.Null));
            Assert.That(data["currentCliVersion"]?.Type, Is.EqualTo(JTokenType.Null));
            Assert.That(data["updateCommand"]?.ToString(), Is.EqualTo(ExpectedCliUpdateCommand()));
        }

        [Test]
        public async Task ProcessRequest_WhenProtocolVersionIsNotAnInteger_ReturnsCliUpdateRequiredError()
        {
            // Verifies malformed protocol values cannot bypass the compatibility gate.
            JsonRpcRequestProcessor processor = CreateProcessor(CreateRegistrarService());

            string response = await processor.ProcessRequest(
                "{\"jsonrpc\":\"2.0\",\"method\":\"get-version\",\"params\":{},\"id\":1," +
                "\"uloop\":{\"protocolVersion\":\"not-a-number\"}}",
                CancellationToken.None);
            JObject data = ParseErrorData(response);

            Assert.That(data["type"]?.ToString(), Is.EqualTo("cli_update_required"));
            Assert.That(data["currentProtocolVersion"]?.Type, Is.EqualTo(JTokenType.Null));
            Assert.That(data["updateCommand"]?.ToString(), Is.EqualTo(ExpectedCliUpdateCommand()));
        }

        [Test]
        public async Task ProcessRequest_WhenProtocolVersionIsOutsideIntRange_ReturnsCliUpdateRequiredError()
        {
            // Verifies oversized protocol values are treated as missing metadata instead of parser failures.
            JsonRpcRequestProcessor processor = CreateProcessor(CreateRegistrarService());

            string response = await processor.ProcessRequest(
                "{\"jsonrpc\":\"2.0\",\"method\":\"get-version\",\"params\":{},\"id\":1," +
                "\"uloop\":{\"protocolVersion\":2147483648}}",
                CancellationToken.None);
            JObject data = ParseErrorData(response);

            Assert.That(data["type"]?.ToString(), Is.EqualTo("cli_update_required"));
            Assert.That(data["currentProtocolVersion"]?.Type, Is.EqualTo(JTokenType.Null));
            Assert.That(data["updateCommand"]?.ToString(), Is.EqualTo(ExpectedCliUpdateCommand()));
        }

        [Test]
        public async Task ProcessRequest_WhenFirstToolWaitsForMainThread_ReturnsServerBusyForSecondTool()
        {
            // Verifies the single-flight gate is checked before queuing on Unity's main-thread dispatcher.
            CapturingMainThreadDispatcher dispatcher = new();
            MainThreadSwitcher.RegisterService(dispatcher);
            UnityCliLoopEditorStateSnapshot.SetPlayStateForTesting(isPlaying: false, isPaused: false);

            UnityCliLoopToolRegistrarService service = CreateRegistrarService();
            service.RegisterCustomTool(new SingleFlightTestTool());
            JsonRpcRequestProcessor processor = CreateProcessor(service);

            Task<string> firstResponseTask = null;
            Task<string> secondResponseTask = null;
            try
            {
                firstResponseTask = processor.ProcessRequestWithEarlyResponseAsync(
                    BuildToolRequest(SingleFlightTestTool.Name, 1),
                    CancellationToken.None,
                    (_, _, _) => Task.CompletedTask);

                Assert.That(dispatcher.PendingContinuationCount, Is.EqualTo(1));

                secondResponseTask = processor.ProcessRequestWithEarlyResponseAsync(
                    BuildToolRequest(SingleFlightTestTool.Name, 2),
                    CancellationToken.None,
                    (_, _, _) => Task.CompletedTask);

                string secondResponse = await AwaitWithTimeout(secondResponseTask, TimeSpan.FromMilliseconds(200));
                JObject error = ParseError(secondResponse);
                JObject data = ParseErrorData(secondResponse);

                Assert.That(error["message"]?.ToString(), Does.Contain(SingleFlightTestTool.Name));
                Assert.That(data["type"]?.ToString(), Is.EqualTo("server_busy"));
                Assert.That(data["runningToolName"]?.ToString(), Is.EqualTo(SingleFlightTestTool.Name));
                Assert.That(data["requestedToolName"]?.ToString(), Is.EqualTo(SingleFlightTestTool.Name));
                Assert.That(data["isPlaying"]?.ToObject<bool>(), Is.False);
                Assert.That(data["isPaused"]?.ToObject<bool>(), Is.False);
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                dispatcher.RunContinuations();
                await DrainTaskIfNeeded(firstResponseTask);
                await DrainTaskIfNeeded(secondResponseTask);
                UnityCliLoopEditorStateSnapshot.ClearForTesting();
                RestoreEditorMainThreadDispatcher();
            }
        }

        [Test]
        public async Task ProcessRequest_WhenAYieldingSnippetWaitsForMainThread_AllowsOnlyASecondSnippet()
        {
            // Verifies a snippet that gives way lets the next snippet in, while every other tool is refused as busy.
            CapturingMainThreadDispatcher dispatcher = new();
            MainThreadSwitcher.RegisterService(dispatcher);
            UnityCliLoopEditorStateSnapshot.SetPlayStateForTesting(isPlaying: false, isPaused: false);

            UnityCliLoopToolRegistrarService service = CreateRegistrarService();
            service.RegisterCustomTool(new ExecuteDynamicCodeTestTool());
            service.RegisterCustomTool(new SingleFlightTestTool());
            JsonRpcRequestProcessor processor = CreateProcessor(service);

            Task<string> firstDynamicCodeTask = null;
            Task<string> secondDynamicCodeTask = null;
            Task<string> otherToolTask = null;
            try
            {
                firstDynamicCodeTask = processor.ProcessRequestWithEarlyResponseAsync(
                    BuildToolRequestWithParams(
                        UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE,
                        "{\"YieldToForegroundRequests\":true}",
                        1),
                    CancellationToken.None,
                    (_, _, _) => Task.CompletedTask);

                Assert.That(dispatcher.PendingContinuationCount, Is.EqualTo(1));

                secondDynamicCodeTask = processor.ProcessRequestWithEarlyResponseAsync(
                    BuildToolRequest(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE, 2),
                    CancellationToken.None,
                    (_, _, _) => Task.CompletedTask);

                Assert.That(dispatcher.PendingContinuationCount, Is.EqualTo(2));
                Assert.That(secondDynamicCodeTask.IsCompleted, Is.False);

                otherToolTask = processor.ProcessRequestWithEarlyResponseAsync(
                    BuildToolRequest(SingleFlightTestTool.Name, 3),
                    CancellationToken.None,
                    (_, _, _) => Task.CompletedTask);

                string otherToolResponse = await AwaitWithTimeout(otherToolTask, TimeSpan.FromMilliseconds(200));
                JObject error = ParseError(otherToolResponse);
                JObject data = ParseErrorData(otherToolResponse);

                Assert.That(error["message"]?.ToString(), Does.Contain(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE));
                Assert.That(error["message"]?.ToString(), Does.Contain(SingleFlightTestTool.Name));
                Assert.That(data["type"]?.ToString(), Is.EqualTo("server_busy"));
                Assert.That(data["runningToolName"]?.ToString(), Is.EqualTo(UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE));
                Assert.That(data["requestedToolName"]?.ToString(), Is.EqualTo(SingleFlightTestTool.Name));
                Assert.That(data["isPlaying"]?.ToObject<bool>(), Is.False);
                Assert.That(data["isPaused"]?.ToObject<bool>(), Is.False);
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                dispatcher.RunContinuations();
                await DrainTaskIfNeeded(firstDynamicCodeTask);
                await DrainTaskIfNeeded(secondDynamicCodeTask);
                await DrainTaskIfNeeded(otherToolTask);
                UnityCliLoopEditorStateSnapshot.ClearForTesting();
                RestoreEditorMainThreadDispatcher();
            }
        }

        [Test]
        public async Task ProcessRequest_WhenToolIsDisabled_ReturnsInternalErrorShape()
        {
            // Verifies disabled tools keep the JSON-RPC internal_error data shape before PR3 folds gates together.
            InMemoryToolSettingsPort toolSettingsPort = new InMemoryToolSettingsPort();
            toolSettingsPort.SetToolEnabled(SingleFlightTestTool.Name, false);
            UnityCliLoopToolRegistrarService service = CreateRegistrarServiceWithToolSettings(toolSettingsPort);
            service.RegisterCustomTool(new SingleFlightTestTool());
            JsonRpcRequestProcessor processor = CreateProcessor(service);

            LogAssert.Expect(LogType.Error, new Regex(@"\[JsonRpcRequestProcessor\] Error: Tool 'single-flight-test' is disabled"));
            string response = await processor.ProcessRequest(
                BuildToolRequest(SingleFlightTestTool.Name, 1),
                CancellationToken.None);
            JObject error = ParseError(response);
            JObject data = ParseErrorData(response);

            Assert.That(error["message"]?.ToString(), Does.Contain(SingleFlightTestTool.Name));
            Assert.That(data["type"]?.ToString(), Is.EqualTo("internal_error"));
        }

        [Test]
        public async Task ProcessRequest_WhenToolRequiresBlockedSecuritySetting_ReturnsSecurityBlockedShape()
        {
            // Verifies security-blocked tools keep their machine-readable JSON-RPC error data.
            UnityCliLoopToolRegistrarService service = CreateRegistrarService();
            service.RegisterCustomTool(new SecurityBlockedTestTool());
            JsonRpcRequestProcessor processor = CreateProcessor(service);

            LogAssert.Expect(LogType.Error, new Regex(@"\[JsonRpcRequestProcessor\] Error: Tool 'security-blocked-test' is blocked by security settings"));
            string response = await processor.ProcessRequest(
                BuildToolRequest(SecurityBlockedTestTool.Name, 1),
                CancellationToken.None);
            JObject data = ParseErrorData(response);

            Assert.That(data["type"]?.ToString(), Is.EqualTo("security_blocked"));
            Assert.That(data["command"]?.ToString(), Is.EqualTo(SecurityBlockedTestTool.Name));
            Assert.That(data["reason"]?.ToString(), Does.Contain("security settings"));
        }

        [Test]
        public async Task ProcessRequest_WhenCompileWaitsForDomainReload_KeepsAcceptedRequestAliveAfterDisconnect()
        {
            // Verifies long compile waits are allowed to persist their result after the CLI response deadline closes.
            UnityCliLoopToolRegistrarService service = CreateRegistrarService();
            service.RegisterCustomTool(new CompileDispatchPolicyTestTool());
            JsonRpcRequestProcessor processor = CreateProcessor(service);

            bool cancelOnClientDisconnect = true;
            string response = await processor.ProcessRequestWithEarlyResponseAsync(
                BuildToolRequestWithParams(
                    UnityCliLoopConstants.TOOL_NAME_COMPILE,
                    "{\"WaitForDomainReload\":true}",
                    1),
                CancellationToken.None,
                (_, shouldCancelOnClientDisconnect, _) =>
                {
                    cancelOnClientDisconnect = shouldCancelOnClientDisconnect;
                    return Task.CompletedTask;
                });
            JObject parsed = JObject.Parse(response);

            Assert.That(parsed["error"], Is.Null);
            Assert.That(parsed["result"], Is.Not.Null);
            Assert.That(cancelOnClientDisconnect, Is.False);
        }

        [Test]
        public async Task ProcessRequest_WhenCompileOmitsReloadWait_KeepsAcceptedRequestAliveAfterDisconnect()
        {
            // Verifies missing compile reload-wait params preserve the default wait contract.
            UnityCliLoopToolRegistrarService service = CreateRegistrarService();
            service.RegisterCustomTool(new CompileDispatchPolicyTestTool());
            JsonRpcRequestProcessor processor = CreateProcessor(service);

            bool cancelOnClientDisconnect = true;
            string response = await processor.ProcessRequestWithEarlyResponseAsync(
                BuildToolRequest(UnityCliLoopConstants.TOOL_NAME_COMPILE, 1),
                CancellationToken.None,
                (_, shouldCancelOnClientDisconnect, _) =>
                {
                    cancelOnClientDisconnect = shouldCancelOnClientDisconnect;
                    return Task.CompletedTask;
                });
            JObject parsed = JObject.Parse(response);

            Assert.That(parsed["error"], Is.Null);
            Assert.That(parsed["result"], Is.Not.Null);
            Assert.That(cancelOnClientDisconnect, Is.False);
        }

        [Test]
        public async Task ProcessRequest_WhenCompileReloadWaitIsNotBoolean_KeepsAcceptedRequestAliveAfterDisconnect()
        {
            // Verifies malformed compile reload-wait params preserve the default wait contract.
            UnityCliLoopToolRegistrarService service = CreateRegistrarService();
            service.RegisterCustomTool(new CompileDispatchPolicyTestTool());
            JsonRpcRequestProcessor processor = CreateProcessor(service);

            bool cancelOnClientDisconnect = true;
            string response = await processor.ProcessRequestWithEarlyResponseAsync(
                BuildToolRequestWithParams(
                    UnityCliLoopConstants.TOOL_NAME_COMPILE,
                    "{\"WaitForDomainReload\":\"false\"}",
                    1),
                CancellationToken.None,
                (_, shouldCancelOnClientDisconnect, _) =>
                {
                    cancelOnClientDisconnect = shouldCancelOnClientDisconnect;
                    return Task.CompletedTask;
                });
            JObject parsed = JObject.Parse(response);

            Assert.That(parsed["error"], Is.Null);
            Assert.That(parsed["result"], Is.Not.Null);
            Assert.That(cancelOnClientDisconnect, Is.False);
        }

        [Test]
        public async Task ProcessRequest_WhenCompileDoesNotWaitForDomainReload_CancelsOnClientDisconnect()
        {
            // Verifies fire-and-forget compile requests still cancel when the CLI connection goes away.
            UnityCliLoopToolRegistrarService service = CreateRegistrarService();
            service.RegisterCustomTool(new CompileDispatchPolicyTestTool());
            JsonRpcRequestProcessor processor = CreateProcessor(service);

            bool cancelOnClientDisconnect = false;
            string response = await processor.ProcessRequestWithEarlyResponseAsync(
                BuildToolRequestWithParams(
                    UnityCliLoopConstants.TOOL_NAME_COMPILE,
                    "{\"WaitForDomainReload\":false}",
                    1),
                CancellationToken.None,
                (_, shouldCancelOnClientDisconnect, _) =>
                {
                    cancelOnClientDisconnect = shouldCancelOnClientDisconnect;
                    return Task.CompletedTask;
                });
            JObject parsed = JObject.Parse(response);

            Assert.That(parsed["error"], Is.Null);
            Assert.That(parsed["result"], Is.Not.Null);
            Assert.That(cancelOnClientDisconnect, Is.True);
        }

        [Test]
        public async Task ProcessRequest_WhenCompileUsesCamelCaseNoReloadWait_CancelsOnClientDisconnect()
        {
            // Verifies JSON-RPC compile dispatch policy matches the camelCase tool deserializer contract.
            UnityCliLoopToolRegistrarService service = CreateRegistrarService();
            service.RegisterCustomTool(new CompileDispatchPolicyTestTool());
            JsonRpcRequestProcessor processor = CreateProcessor(service);

            bool cancelOnClientDisconnect = false;
            string response = await processor.ProcessRequestWithEarlyResponseAsync(
                BuildToolRequestWithParams(
                    UnityCliLoopConstants.TOOL_NAME_COMPILE,
                    "{\"waitForDomainReload\":false}",
                    1),
                CancellationToken.None,
                (_, shouldCancelOnClientDisconnect, _) =>
                {
                    cancelOnClientDisconnect = shouldCancelOnClientDisconnect;
                    return Task.CompletedTask;
                });
            JObject parsed = JObject.Parse(response);

            Assert.That(parsed["error"], Is.Null);
            Assert.That(parsed["result"], Is.Not.Null);
            Assert.That(cancelOnClientDisconnect, Is.True);
        }

        [Test]
        public async Task ProcessRequest_AfterGetHierarchyReturns_AllowsImmediateGetLogs()
        {
            // Verifies a completed get-hierarchy response releases the single-flight gate before the next tool request.
            CapturingMainThreadDispatcher dispatcher = new();
            MainThreadSwitcher.RegisterService(dispatcher);

            JsonRpcRequestProcessor processor = CreateProcessor(CreateRegistrarService());

            string hierarchyResponse = null;
            Task<string> hierarchyResponseTask = null;
            Task<string> logsResponseTask = null;
            try
            {
                hierarchyResponseTask = processor.ProcessRequestWithEarlyResponseAsync(
                    BuildToolRequestWithParams(
                        UnityCliLoopConstants.TOOL_NAME_GET_HIERARCHY,
                        "{\"MaxDepth\":0,\"IncludeComponents\":false}",
                        1),
                    CancellationToken.None,
                    (_, _, _) => Task.CompletedTask);

                Assert.That(dispatcher.PendingContinuationCount, Is.EqualTo(1));
                dispatcher.RunContinuations();
                hierarchyResponse = await AwaitWithTimeout(hierarchyResponseTask, TimeSpan.FromSeconds(1));
                JObject parsedHierarchy = JObject.Parse(hierarchyResponse);

                Assert.That(parsedHierarchy["error"], Is.Null);
                JObject hierarchyResult = (JObject)parsedHierarchy["result"];
                // The hierarchy comes back inline or as a file depending on the open scenes; either is a success.
                Assert.That(hierarchyResult.ContainsKey("Hierarchy"), Is.Not.EqualTo(hierarchyResult.ContainsKey("HierarchyFilePath")));

                logsResponseTask = processor.ProcessRequestWithEarlyResponseAsync(
                    BuildToolRequestWithParams(
                        UnityCliLoopConstants.TOOL_NAME_GET_LOGS,
                        "{\"SearchText\":\"text that no log holds\"}",
                        2),
                    CancellationToken.None,
                    (_, _, _) => Task.CompletedTask);

                Assert.That(dispatcher.PendingContinuationCount, Is.EqualTo(1));
                dispatcher.RunContinuations();
                string logsResponse = await AwaitWithTimeout(logsResponseTask, TimeSpan.FromSeconds(1));
                JObject parsedLogs = JObject.Parse(logsResponse);

                Assert.That(parsedLogs["error"], Is.Null);
                Assert.That(parsedLogs["result"]?["DisplayedCount"]?.ToObject<int>(), Is.EqualTo(0));
            }
            finally
            {
                dispatcher.RunContinuations();
                await DrainTaskIfNeeded(hierarchyResponseTask);
                await DrainTaskIfNeeded(logsResponseTask);
                DeleteHierarchyFileFromResponse(hierarchyResponse);
                RestoreEditorMainThreadDispatcher();
            }
        }

        [Test]
        public async Task ProcessRequest_WhenInternalBridgeCommandRuns_SwitchesToMainThread()
        {
            // Verifies CLI-only bridge commands keep Unity API access on the editor thread.
            CapturingMainThreadDispatcher dispatcher = new();
            MainThreadSwitcher.RegisterService(dispatcher);
            JsonRpcRequestProcessor processor = CreateProcessor(CreateRegistrarService());

            Task<string> responseTask = null;
            try
            {
                responseTask = processor.ProcessRequestWithEarlyResponseAsync(
                    BuildToolRequest(UnityCliLoopConstants.COMMAND_NAME_GET_VERSION, 1),
                    CancellationToken.None,
                    (_, _, _) => Task.CompletedTask);

                Assert.That(dispatcher.PendingContinuationCount, Is.EqualTo(1));
                Assert.That(responseTask.IsCompleted, Is.False);

                dispatcher.RunContinuations();
                string response = await AwaitWithTimeout(responseTask, TimeSpan.FromMilliseconds(200));
                JObject parsed = JObject.Parse(response);

                Assert.That(parsed["error"], Is.Null);
                Assert.That(parsed["result"], Is.Not.Null);
            }
            finally
            {
                dispatcher.RunContinuations();
                await DrainTaskIfNeeded(responseTask);
                RestoreEditorMainThreadDispatcher();
            }
        }

        [Test]
        public async Task ProcessRequest_WhenMainThreadSwitchIsCanceled_ReleasesExecutionGateWithoutError()
        {
            // Verifies client disconnects stop waiting requests before Unity pumps delayed editor continuations.
            CapturingMainThreadDispatcher dispatcher = new();
            MainThreadSwitcher.RegisterService(dispatcher);

            UnityCliLoopToolRegistrarService service = CreateRegistrarService();
            service.RegisterCustomTool(new SingleFlightTestTool());
            JsonRpcRequestProcessor processor = CreateProcessor(service);

            using CancellationTokenSource cancellationSource = new CancellationTokenSource();
            Task<string> canceledResponseTask = null;
            Task<string> secondResponseTask = null;
            try
            {
                canceledResponseTask = processor.ProcessRequestWithEarlyResponseAsync(
                    BuildToolRequest(SingleFlightTestTool.Name, 1),
                    cancellationSource.Token,
                    (_, _, _) => Task.CompletedTask);

                Assert.That(dispatcher.PendingContinuationCount, Is.EqualTo(1));

                cancellationSource.Cancel();
                await AwaitCancellationWithTimeout(canceledResponseTask, TimeSpan.FromMilliseconds(200));

                secondResponseTask = processor.ProcessRequestWithEarlyResponseAsync(
                    BuildToolRequest(SingleFlightTestTool.Name, 2),
                    CancellationToken.None,
                    (_, _, _) => Task.CompletedTask);

                Assert.That(secondResponseTask.IsCompleted, Is.False);

                dispatcher.RunContinuations();
                string secondResponse = await AwaitWithTimeout(secondResponseTask, TimeSpan.FromMilliseconds(200));
                JObject parsed = JObject.Parse(secondResponse);

                Assert.That(parsed["error"], Is.Null);
                Assert.That(parsed["result"], Is.Not.Null);
            }
            finally
            {
                dispatcher.RunContinuations();
                await DrainTaskIfNeeded(canceledResponseTask);
                await DrainTaskIfNeeded(secondResponseTask);
                RestoreEditorMainThreadDispatcher();
            }
        }

        private static UnityCliLoopToolRegistrarService CreateRegistrarService()
        {
            return UnityCliLoopToolRegistrarTestFactory.Create(UnityCliLoopToolDiscovery.DiscoverTools);
        }

        private static UnityCliLoopToolRegistrarService CreateRegistrarServiceWithToolSettings(IToolSettingsPort toolSettingsPort)
        {
            return new UnityCliLoopToolRegistrarService(
                new EmptyInternalToolNameProvider(),
                toolSettingsPort,
                new UnityCliLoopToolExecutionService(new NoOpEditorRuntimeStatePort()),
                UnityCliLoopToolDiscovery.DiscoverTools);
        }

        private static JsonRpcRequestProcessor CreateProcessor(UnityCliLoopToolRegistrarService service)
        {
            UnityCliLoopExecutionRouter executionRouter = new(
                service,
                new EditorExecutionActivity(new InertProcessActivityApi()),
                new EditorDialogTracker(),
                ToolCatalogCachePublisher.CreateForEditor());
            return new JsonRpcRequestProcessor(executionRouter);
        }

        private static string BuildGetVersionRequest(int protocolVersion)
        {
            return
                "{\"jsonrpc\":\"2.0\",\"method\":\"get-version\",\"params\":{},\"id\":1,\"uloop\":{\"protocolVersion\":" +
                protocolVersion +
                "}}";
        }

        private static string ExpectedCliUpdateCommand()
        {
            return "uloop update";
        }

        private static string BuildToolRequest(string toolName, int id)
        {
            return
                "{\"jsonrpc\":\"2.0\",\"method\":\"" +
                toolName +
                "\",\"params\":{},\"id\":" +
                id +
                ",\"uloop\":{\"protocolVersion\":" +
                CliConstants.REQUIRED_CLI_PROTOCOL_VERSION +
                ",\"acceptsDispatchAck\":true}}";
        }

        private static string BuildToolRequestWithParams(string toolName, string paramsJson, int id)
        {
            return
                "{\"jsonrpc\":\"2.0\",\"method\":\"" +
                toolName +
                "\",\"params\":" +
                paramsJson +
                ",\"id\":" +
                id +
                ",\"uloop\":{\"protocolVersion\":" +
                CliConstants.REQUIRED_CLI_PROTOCOL_VERSION +
                ",\"acceptsDispatchAck\":true}}";
        }

        private static string BuildHeartbeatNegotiatedToolRequest(string toolName, int id)
        {
            return
                "{\"jsonrpc\":\"2.0\",\"method\":\"" +
                toolName +
                "\",\"params\":{},\"id\":" +
                id +
                ",\"uloop\":{\"protocolVersion\":" +
                CliConstants.REQUIRED_CLI_PROTOCOL_VERSION +
                ",\"acceptsDispatchAck\":true,\"acceptsHeartbeat\":true}}";
        }

        private static string BuildToolRequestWithMetadata(string toolName, int id, string metadataJson)
        {
            return
                "{\"jsonrpc\":\"2.0\",\"method\":\"" +
                toolName +
                "\",\"params\":{},\"id\":" +
                id +
                ",\"uloop\":{\"protocolVersion\":" +
                CliConstants.REQUIRED_CLI_PROTOCOL_VERSION +
                "," +
                metadataJson +
                "}}";
        }

        private static JObject ParseErrorData(string response)
        {
            JObject error = ParseError(response);
            JObject data = error["data"] as JObject;
            Assert.That(data, Is.Not.Null);
            return data;
        }

        private static JObject ParseError(string response)
        {
            JObject parsed = JObject.Parse(response);
            JObject error = parsed["error"] as JObject;
            Assert.That(error, Is.Not.Null);
            return error;
        }

        private static async Task<string> AwaitWithTimeout(Task<string> task, TimeSpan timeout)
        {
            Task timeoutTask = Task.Delay(timeout);
            Task completedTask = await Task.WhenAny(task, timeoutTask);
            Assert.That(completedTask, Is.SameAs(task), $"Task did not complete within {timeout.TotalMilliseconds}ms.");
            return await task;
        }

        private static async Task AwaitCancellationWithTimeout(Task<string> task, TimeSpan timeout)
        {
            Task timeoutTask = Task.Delay(timeout);
            Task completedTask = await Task.WhenAny(task, timeoutTask);
            Assert.That(completedTask, Is.SameAs(task), $"Task did not cancel within {timeout.TotalMilliseconds}ms.");
            Assert.That(task.IsCanceled, Is.True, "Request cancellation should bubble out without becoming a JSON-RPC error.");
        }

        private static async Task DrainTaskIfNeeded(Task<string> task)
        {
            if (task == null || task.IsCompleted)
            {
                return;
            }

            await AwaitWithTimeout(task, TimeSpan.FromSeconds(1));
        }

        private static void DeleteHierarchyFileFromResponse(string response)
        {
            if (string.IsNullOrEmpty(response))
            {
                return;
            }

            JObject parsed = JObject.Parse(response);
            string relativePath = parsed["result"]?["HierarchyFilePath"]?.ToString();
            if (string.IsNullOrEmpty(relativePath))
            {
                return;
            }

            string projectRoot = Path.GetFullPath(UnityCliLoopPathResolver.GetProjectRoot());
            string absolutePath = Path.GetFullPath(Path.Combine(projectRoot, relativePath));
            string projectRootPrefix = projectRoot.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal)
                ? projectRoot
                : projectRoot + Path.DirectorySeparatorChar;
            if (!string.Equals(absolutePath, projectRoot, StringComparison.Ordinal)
                && !absolutePath.StartsWith(projectRootPrefix, StringComparison.Ordinal))
            {
                return;
            }

            if (File.Exists(absolutePath))
            {
                File.Delete(absolutePath);
            }
        }

        private static void RestoreEditorMainThreadDispatcher()
        {
            EditorMainThreadDispatcher dispatcher = new();
            MainThreadSwitcher.RegisterService(dispatcher);
            dispatcher.Initialize();
        }

        private sealed class CapturingMainThreadDispatcher : IMainThreadDispatcher
        {
            private readonly Queue<Action> _continuations = new();

            public bool IsMainThread => false;

            public int PendingContinuationCount => _continuations.Count;

            public void Initialize()
            {
            }

            public void AddContinuation(Action continuation)
            {
                Assert.That(continuation, Is.Not.Null);
                _continuations.Enqueue(continuation);
            }

            public void RunContinuations()
            {
                while (_continuations.Count > 0)
                {
                    Action continuation = _continuations.Dequeue();
                    continuation();
                }
            }
        }

        private sealed class SingleFlightTestTool : IUnityCliLoopTool
        {
            public const string Name = "single-flight-test";

            public string ToolName => Name;

            public ToolParameterSchema ParameterSchema => new();

            public Task<UnityCliLoopToolResponse> ExecuteAsync(JToken paramsToken, CancellationToken ct)
            {
                return Task.FromResult<UnityCliLoopToolResponse>(new SingleFlightTestResponse());
            }
        }

        private sealed class ExecuteDynamicCodeTestTool : IUnityCliLoopTool
        {
            public string ToolName => UnityCliLoopConstants.TOOL_NAME_EXECUTE_DYNAMIC_CODE;

            public ToolParameterSchema ParameterSchema => new();

            public Task<UnityCliLoopToolResponse> ExecuteAsync(JToken paramsToken, CancellationToken ct)
            {
                return Task.FromResult<UnityCliLoopToolResponse>(new SingleFlightTestResponse());
            }
        }

        private sealed class CompileDispatchPolicyTestTool : IUnityCliLoopTool
        {
            public string ToolName => UnityCliLoopConstants.TOOL_NAME_COMPILE;

            public ToolParameterSchema ParameterSchema => new();

            public Task<UnityCliLoopToolResponse> ExecuteAsync(JToken paramsToken, CancellationToken ct)
            {
                return Task.FromResult<UnityCliLoopToolResponse>(new SingleFlightTestResponse());
            }
        }

        // The enum currently has only None, so an undefined value is the only way to exercise security-blocked handling.
        [UnityCliLoopTool(RequiredSecuritySetting = (UnityCliLoopSecuritySetting)999)]
        private sealed class SecurityBlockedTestTool : IUnityCliLoopTool
        {
            public const string Name = "security-blocked-test";

            public string ToolName => Name;

            public ToolParameterSchema ParameterSchema => new();

            public Task<UnityCliLoopToolResponse> ExecuteAsync(JToken paramsToken, CancellationToken ct)
            {
                return Task.FromResult<UnityCliLoopToolResponse>(new SingleFlightTestResponse());
            }
        }

        private sealed class InMemoryToolSettingsPort : IToolSettingsPort
        {
            private readonly HashSet<string> _disabledTools = new();

            public bool IsToolEnabled(string toolName)
            {
                return !_disabledTools.Contains(toolName);
            }

            public void SetToolEnabled(string toolName, bool enabled)
            {
                if (enabled)
                {
                    _disabledTools.Remove(toolName);
                    return;
                }

                _disabledTools.Add(toolName);
            }

            public string[] GetDisabledTools()
            {
                string[] disabledTools = new string[_disabledTools.Count];
                _disabledTools.CopyTo(disabledTools);
                return disabledTools;
            }

            public void InvalidateCache()
            {
            }
        }

        private sealed class SingleFlightTestResponse : UnityCliLoopToolResponse
        {
        }
    }
}
