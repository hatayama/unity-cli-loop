using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.ToolContracts;

using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Owns at most one resident transform worker process (`dotnet worker.dll --serve`) and runs
    /// transform requests through it one at a time, so callers pay the dotnet start-up cost once
    /// per Editor session instead of once per run.
    ///
    /// Concurrency: a single conversation gate serializes bootstrap, process start, and the
    /// request/response exchange; a separate state lock guards the process reference and the
    /// lifecycle generation so <see cref="Shutdown"/> never waits behind a running request.
    ///
    /// Lifecycle: <see cref="Shutdown"/> bumps the generation and terminates the process. A request
    /// that observes a generation change ends as <see cref="TransformWorkerHostResultKind.LifecycleClosed"/>
    /// and never starts a new process. If the Editor itself dies while a request is in flight, the
    /// worker lives until that RunTransform finishes and remains as an orphan if it hangs; the
    /// one-shot worker has the same property (a child outlives a dead parent until it completes),
    /// so this is accepted as equivalent. Between requests the worker exits on its own when its
    /// stdin closes or after the idle timeout.
    /// </summary>
    internal sealed class TransformWorkerHost
    {
        private const int MaxConversationAttempts = 2;

        public static readonly TransformWorkerHost Shared = new TransformWorkerHost(
            new TransformWorkerLaunchTargetResolution().ResolveAsync,
            TransformWorkerProcessChannel.Start,
            HotReloadConstants.WorkerProcessTimeoutMilliseconds);

        private readonly TransformWorkerLaunchTargetResolver _resolveLaunchTarget;
        private readonly TransformWorkerChannelFactory _channelFactory;
        private readonly int _responseTimeoutMilliseconds;
        private readonly TransformWorkerChannelTermination _channelTermination = new TransformWorkerChannelTermination();
        private readonly SemaphoreSlim _conversationGate = new SemaphoreSlim(1, 1);
        private readonly object _stateLock = new object();

        private ITransformWorkerChannel _channel;
        private string _channelWorkerDirectory;
        private int _generation;
        private int _launchCount;

        public TransformWorkerHost(
            TransformWorkerLaunchTargetResolver resolveLaunchTarget,
            TransformWorkerChannelFactory channelFactory,
            int responseTimeoutMilliseconds)
        {
            if (resolveLaunchTarget == null)
            {
                throw new ArgumentNullException(nameof(resolveLaunchTarget));
            }

            if (channelFactory == null)
            {
                throw new ArgumentNullException(nameof(channelFactory));
            }

            if (responseTimeoutMilliseconds <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(responseTimeoutMilliseconds));
            }

            _resolveLaunchTarget = resolveLaunchTarget;
            _channelFactory = channelFactory;
            _responseTimeoutMilliseconds = responseTimeoutMilliseconds;
        }

        /// <summary>Number of worker processes started so far; tests use it to prove reuse.</summary>
        public int LaunchCount
        {
            get
            {
                lock (_stateLock)
                {
                    return _launchCount;
                }
            }
        }

        /// <summary>Id of the live worker, or null when none is running.</summary>
        public int? CurrentProcessId
        {
            get
            {
                lock (_stateLock)
                {
                    return _channel == null || _channel.HasExited ? (int?)null : _channel.Id;
                }
            }
        }

        /// <summary>
        /// Runs one transform request through the resident worker, starting or restarting it as
        /// needed. Never throws for worker or protocol failures; cancellation propagates as
        /// <see cref="OperationCanceledException"/> after the in-flight worker has been discarded.
        /// </summary>
        public async Task<TransformWorkerHostResult> RunAsync(TransformWorkerInputDto input, CancellationToken ct)
        {
            Debug.Assert(input != null, "input must not be null.");
            Debug.Assert(input.sources != null && input.sources.Length > 0, "sources must not be empty.");

            // Why start the clock before the gate: the caller's wait for an earlier request is
            // part of this request's latency, so a queued request must not be granted a fresh
            // response budget once it finally reaches the worker.
            Stopwatch deadline = Stopwatch.StartNew();
            TransformWorkerRequestTiming timing = new TransformWorkerRequestTiming();

            // Why WaitAsync before the try: a cancel while queued must not release a gate this
            // request never acquired.
            using (timing.Measure(TransformWorkerRequestTiming.GateWaitStep))
            {
                await _conversationGate.WaitAsync(ct).ConfigureAwait(false);
            }

            try
            {
                int generation = ReadGeneration();
                TransformWorkerLaunchTarget target;
                using (timing.Measure(TransformWorkerRequestTiming.ResolveLaunchTargetStep))
                {
                    target = await _resolveLaunchTarget(ct).ConfigureAwait(false);
                }

                TransformWorkerHostResult result = target.Success
                    ? await RunConversationsAsync(input, target, generation, deadline, timing, ct).ConfigureAwait(false)
                    : TransformWorkerHostResult.Failure(TransformWorkerHostResultKind.BootstrapFailed, target.ErrorMessage);
                LogRequestTiming(input, result, timing, deadline.ElapsedMilliseconds);
                // Why one exit: results are built in many places, and attaching here gives every
                // path a timing without touching each of them.
                return result.WithTiming(timing);
            }
            finally
            {
                _conversationGate.Release();
            }
        }

        /// <summary>
        /// Terminates the resident worker and invalidates every in-flight request. Safe to call
        /// from lifecycle callbacks while a request is running; it does not wait for the gate.
        /// </summary>
        public void Shutdown(string trigger)
        {
            Debug.Assert(!string.IsNullOrEmpty(trigger), "trigger must not be empty.");

            ITransformWorkerChannel channel;
            lock (_stateLock)
            {
                _generation++;
                channel = _channel;
                _channel = null;
                _channelWorkerDirectory = null;
            }

            if (channel == null)
            {
                return;
            }

            // Why read the id first: the channel is disposed when it is terminated and a disposed
            // process no longer exposes its id.
            int processId = channel.Id;
            _channelTermination.Terminate(channel);
            VibeLogger.LogInfo(
                HotReloadConstants.VibeLogWorkerHostShutdown,
                "Resident transform worker stopped.",
                new { trigger, processId });
        }

        private async Task<TransformWorkerHostResult> RunConversationsAsync(
            TransformWorkerInputDto input,
            TransformWorkerLaunchTarget target,
            int generation,
            Stopwatch deadline,
            TransformWorkerRequestTiming timing,
            CancellationToken ct)
        {
            using (TransformWorkerRequestFiles requestFiles = new TransformWorkerRequestFiles())
            {
                string inputJsonPath;
                using (timing.Measure(TransformWorkerRequestTiming.WriteInputStep))
                {
                    inputJsonPath = requestFiles.WriteInputJson(input);
                }

                string outputJsonPath = requestFiles.OutputJsonPath;
                string requestLine = TransformWorkerServeProtocol.EncodeRequestLine(inputJsonPath, outputJsonPath);

                string lastBrokenReason = string.Empty;
                for (int attempt = 1; attempt <= MaxConversationAttempts; attempt++)
                {
                    if (IsGenerationClosed(generation))
                    {
                        return LifecycleClosed("before starting attempt " + attempt);
                    }

                    // Why give up before touching a process: the budget is already spent, and the
                    // worker that would serve this attempt is healthy and must not be killed for it.
                    if (RemainingMilliseconds(deadline) <= 0)
                    {
                        return TransformWorkerHostResult.Failure(
                            TransformWorkerHostResultKind.TimedOut,
                            "Transform worker request exceeded " + _responseTimeoutMilliseconds
                            + " ms before attempt " + attempt + " could start.");
                    }

                    // Counted only here: a request that gave up before touching a process began none.
                    timing.MarkAttempt();
                    TransformWorkerConversationOutcome outcome = await RunOneConversationAsync(
                        target, requestLine, outputJsonPath, input.sources.Length, generation, deadline, timing, ct).ConfigureAwait(false);
                    if (outcome.Result != null)
                    {
                        return outcome.Result;
                    }

                    lastBrokenReason = outcome.BrokenReason;
                    VibeLogger.LogWarning(
                        HotReloadConstants.VibeLogWorkerHostBrokenConversation,
                        "Resident transform worker conversation broke; the process was discarded.",
                        new { attempt, reason = lastBrokenReason });
                }

                if (IsGenerationClosed(generation))
                {
                    return LifecycleClosed("after the last attempt broke");
                }

                return TransformWorkerHostResult.Failure(
                    TransformWorkerHostResultKind.RetryExhausted,
                    "Resident transform worker conversation broke " + MaxConversationAttempts
                    + " times in a row. Last reason: " + lastBrokenReason);
            }
        }

        // One exchange with one process. Returns a final result, or a broken-conversation reason
        // after the process has been discarded so the caller may try once more.
        private async Task<TransformWorkerConversationOutcome> RunOneConversationAsync(
            TransformWorkerLaunchTarget target,
            string requestLine,
            string outputJsonPath,
            int expectedFileCount,
            int generation,
            Stopwatch deadline,
            TransformWorkerRequestTiming timing,
            CancellationToken ct)
        {
            ITransformWorkerChannel channel = EnsureChannel(target, generation, timing, out string startFailure, out bool lifecycleClosed);
            if (channel == null)
            {
                return lifecycleClosed
                    ? TransformWorkerConversationOutcome.Final(LifecycleClosed("while starting the worker"))
                    : TransformWorkerConversationOutcome.Broken(startFailure);
            }

            if (IsGenerationClosed(generation))
            {
                // Why discard: a Shutdown that ran while this channel was being handed back saw
                // the registered channel and may have taken it, but a channel registered after it
                // read the state would otherwise stay alive with nobody owning it.
                DiscardChannel(channel);
                return TransformWorkerConversationOutcome.Final(LifecycleClosed("before sending the request"));
            }

            try
            {
                string header;
                using (timing.Measure(TransformWorkerRequestTiming.ResponseWaitStep))
                {
                    channel.RequestWriter.WriteLine(requestLine);
                    channel.RequestWriter.Flush();
                    header = await ReadWithinDeadlineAsync(channel, deadline, ct).ConfigureAwait(false);
                }

                // Why outside the measured scope: killing a hung process is not time spent waiting.
                if (header == null)
                {
                    return await HandleMissingLineAsync(channel, deadline, "response header").ConfigureAwait(false);
                }

                if (!TransformWorkerServeProtocol.TryParseResponseHeader(header, out int exitCode, out int diagnosticByteCount))
                {
                    DiscardChannel(channel);
                    return TransformWorkerConversationOutcome.Broken("unrecognized response header: " + header);
                }

                string diagnosticsLine;
                using (timing.Measure(TransformWorkerRequestTiming.ResponseWaitStep))
                {
                    diagnosticsLine = await ReadWithinDeadlineAsync(channel, deadline, ct).ConfigureAwait(false);
                }

                if (diagnosticsLine == null)
                {
                    return await HandleMissingLineAsync(channel, deadline, "diagnostics line").ConfigureAwait(false);
                }

                if (!TransformWorkerServeProtocol.TryDecodeDiagnostics(diagnosticsLine, diagnosticByteCount, out string diagnostics))
                {
                    DiscardChannel(channel);
                    return TransformWorkerConversationOutcome.Broken("diagnostics payload did not match its declared length");
                }

                // Why check here and not again later: from this point on nothing touches the
                // process, so a shutdown that lands after this line cannot corrupt the result.
                if (IsGenerationClosed(generation))
                {
                    return TransformWorkerConversationOutcome.Final(LifecycleClosed("after receiving the response"));
                }

                return InterpretResponse(channel, exitCode, diagnostics, outputJsonPath, expectedFileCount, timing);
            }
            catch (IOException ex)
            {
                DiscardChannel(channel);
                return TransformWorkerConversationOutcome.Broken("pipe failure: " + ex.Message);
            }
            catch (ObjectDisposedException ex)
            {
                DiscardChannel(channel);
                return TransformWorkerConversationOutcome.Broken("pipe closed: " + ex.Message);
            }
            catch (OperationCanceledException)
            {
                // Why discard: the worker may still be mid-request; its late response would
                // desynchronize the next conversation.
                DiscardChannel(channel);
                throw;
            }
        }

        private TransformWorkerConversationOutcome InterpretResponse(
            ITransformWorkerChannel channel,
            int exitCode,
            string diagnostics,
            string outputJsonPath,
            int expectedFileCount,
            TransformWorkerRequestTiming timing)
        {
            if (exitCode != 0)
            {
                // The request itself failed; the process is healthy and stays for the next one.
                return TransformWorkerConversationOutcome.Final(TransformWorkerHostResult.Failure(
                    TransformWorkerHostResultKind.WorkerFailed,
                    "Transform worker exited with code " + exitCode
                    + ".\nstdout:\n" + diagnostics
                    + "\nstderr:\n" + channel.ReadStandardErrorTail()));
            }

            TransformWorkerOutputDto output;
            string readError;
            using (timing.Measure(TransformWorkerRequestTiming.ReadOutputStep))
            {
                output = TransformWorkerOutputReader.TryRead(outputJsonPath, out readError);
            }

            if (output == null)
            {
                // Why broken and not WorkerFailed: exit 0 without a usable output file means the
                // frame and the file system disagree, which only a fresh process can rule out.
                DiscardChannel(channel);
                return TransformWorkerConversationOutcome.Broken(readError);
            }

            if (HasRunLevelParseErrors(output))
            {
                // Why kept on this failure: the worker ran its stages and wrote their times, and the
                // failed result carries no output for the timing entry to read them from.
                timing.RecordWorkerSteps(output.timings);
                return TransformWorkerConversationOutcome.Final(TransformWorkerHostResult.Failure(
                    TransformWorkerHostResultKind.WorkerFailed,
                    string.Join("\n", output.parseErrors)));
            }

            // Why the row count is judged here and not only by the client: a request answered with
            // a row count it cannot match means the frame and the file system disagree, the same
            // class of trouble as a missing file, and only a fresh process can rule it out. A run
            // that reported parse errors is the one case where a different count is expected, and
            // that case already returned above.
            int fileRowCount = output.files == null ? 0 : output.files.Length;
            if (fileRowCount != expectedFileCount)
            {
                DiscardChannel(channel);
                return TransformWorkerConversationOutcome.Broken(
                    "worker output carried " + fileRowCount + " file rows for " + expectedFileCount + " sources");
            }

            timing.RecordWorkerSteps(output.timings);
            return TransformWorkerConversationOutcome.Final(TransformWorkerHostResult.Completed(output));
        }

        // The output is still as the worker wrote it, so an omitted array reads as null here.
        private static bool HasRunLevelParseErrors(TransformWorkerOutputDto output)
        {
            return output.parseErrors != null && output.parseErrors.Length > 0;
        }

        private async Task<TransformWorkerConversationOutcome> HandleMissingLineAsync(
            ITransformWorkerChannel channel,
            Stopwatch deadline,
            string expectedLine)
        {
            if (deadline.ElapsedMilliseconds < _responseTimeoutMilliseconds)
            {
                DiscardChannel(channel);
                return TransformWorkerConversationOutcome.Broken("worker closed its output before the " + expectedLine);
            }

            // Why no retry: a hang is a property of this request as much as of the process, and a
            // second 120 s wait would double the worst case for callers.
            int processId = channel.Id;
            await Task.Run(() => DiscardChannel(channel)).ConfigureAwait(false);
            return TransformWorkerConversationOutcome.Final(TransformWorkerHostResult.Failure(
                TransformWorkerHostResultKind.TimedOut,
                "Transform worker did not answer within " + _responseTimeoutMilliseconds
                + " ms (waiting for the " + expectedLine + "); process " + processId + " was killed."));
        }

        private async Task<string> ReadWithinDeadlineAsync(ITransformWorkerChannel channel, Stopwatch deadline, CancellationToken ct)
        {
            int remaining = RemainingMilliseconds(deadline);
            return await TransformWorkerHostLineReader.ReadLineAsync(channel.ResponseReader, remaining, ct).ConfigureAwait(false);
        }

        // Milliseconds of the request's single response budget that are still unspent.
        private int RemainingMilliseconds(Stopwatch deadline)
        {
            return _responseTimeoutMilliseconds - (int)Math.Min(deadline.ElapsedMilliseconds, int.MaxValue);
        }

        // Returns the live channel for the target directory, starting a new process when none is
        // alive or the compiled worker moved. Null when the process could not start (with a reason)
        // or when a shutdown landed while it was starting (lifecycleClosed).
        private ITransformWorkerChannel EnsureChannel(
            TransformWorkerLaunchTarget target,
            int generation,
            TransformWorkerRequestTiming timing,
            out string startFailure,
            out bool lifecycleClosed)
        {
            startFailure = null;
            lifecycleClosed = false;
            ITransformWorkerChannel stale = null;
            lock (_stateLock)
            {
                if (_channel != null && !_channel.HasExited && _channelWorkerDirectory == target.WorkerDirectory)
                {
                    return _channel;
                }

                stale = _channel;
                _channel = null;
                _channelWorkerDirectory = null;
            }

            bool restarted = stale != null;
            if (stale != null)
            {
                _channelTermination.Terminate(stale);
            }

            ITransformWorkerChannel started;
            // Only the spawn: the worker's start-up until it reads the request is in the response wait.
            using (timing.Measure(TransformWorkerRequestTiming.ProcessStartStep))
            {
                started = _channelFactory(target.WorkerDirectory, target.DotnetHostPath);
            }

            if (started == null)
            {
                startFailure = "worker process could not be started from " + target.WorkerDirectory;
                return null;
            }

            int launchCount;
            lock (_stateLock)
            {
                if (_generation != generation)
                {
                    // Shutdown ran while this process was starting, so it saw no channel to take;
                    // this request owns the process and must end it instead of registering it.
                    lifecycleClosed = true;
                }
                else
                {
                    _channel = started;
                    _channelWorkerDirectory = target.WorkerDirectory;
                    _launchCount++;
                }

                launchCount = _launchCount;
            }

            if (lifecycleClosed)
            {
                _channelTermination.Terminate(started);
                return null;
            }

            timing.MarkWorkerStarted();
            VibeLogger.LogInfo(
                restarted ? HotReloadConstants.VibeLogWorkerHostRestarted : HotReloadConstants.VibeLogWorkerHostStarted,
                restarted ? "Resident transform worker restarted." : "Resident transform worker started.",
                new { processId = started.Id, launchCount, workerDirectory = target.WorkerDirectory });
            return started;
        }

        private void LogRequestTiming(
            TransformWorkerInputDto input,
            TransformWorkerHostResult result,
            TransformWorkerRequestTiming timing,
            long totalMs)
        {
            List<object> steps = new List<object>(timing.Steps.Count);
            foreach (KeyValuePair<string, long> step in timing.Steps)
            {
                steps.Add(new { step = step.Key, ms = step.Value });
            }

            // Empty when no output decided the request, such as a non-zero exit code, and when an
            // older worker writes no timings.
            IReadOnlyList<TransformWorkerTimingStepDto> workerSteps = timing.WorkerSteps;
            VibeLogger.LogInfo(
                HotReloadConstants.VibeLogWorkerRequestTiming,
                "Resident transform worker request timing.",
                new
                {
                    operation = string.IsNullOrEmpty(input.operation) ? "transform" : input.operation,
                    kind = result.Kind.ToString(),
                    workerStarted = timing.WorkerStarted,
                    attempts = timing.Attempts,
                    launchCount = LaunchCount,
                    totalMs,
                    steps = steps.ToArray(),
                    workerSteps
                });
        }

        // Removes and terminates the channel only if it is still the current one; a concurrent
        // Shutdown that already took it owns its termination.
        private void DiscardChannel(ITransformWorkerChannel channel)
        {
            lock (_stateLock)
            {
                if (!ReferenceEquals(_channel, channel))
                {
                    return;
                }

                _channel = null;
                _channelWorkerDirectory = null;
            }

            _channelTermination.Terminate(channel);
        }

        private int ReadGeneration()
        {
            lock (_stateLock)
            {
                return _generation;
            }
        }

        private bool IsGenerationClosed(int generation)
        {
            return ReadGeneration() != generation;
        }

        private TransformWorkerHostResult LifecycleClosed(string when)
        {
            VibeLogger.LogInfo(
                HotReloadConstants.VibeLogWorkerHostLifecycleClosed,
                "Resident transform worker request abandoned because the host was shut down.",
                new { when });
            return TransformWorkerHostResult.Failure(
                TransformWorkerHostResultKind.LifecycleClosed,
                "The resident transform worker was shut down " + when + ".");
        }
    }
}
