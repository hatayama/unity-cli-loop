using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.ToolContracts;
using io.github.hatayama.UnityCliLoop.Domain;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    // Guards the facade/service split introduced by the onion-architecture refactor.
    /// <summary>
    /// Test fixture that verifies Static Facade State Guard behavior.
    /// </summary>
    public sealed class StaticFacadeStateGuardTests
    {
        private static readonly string[] MigratedFacadePaths = new string[]
        {
            "Packages/src/Editor/Application/CliSetupApplicationService.cs",
            "Packages/src/Editor/Application/UnityCliLoopToolRegistrar.cs",
            "Packages/src/Editor/FirstPartyTools/ExecuteDynamicCode/DynamicCodeServices.cs",
            "Packages/src/Editor/FirstPartyTools/ExecuteDynamicCode/Execution/DynamicCodeForegroundWarmupState.cs",
            "Packages/src/Editor/FirstPartyTools/ExecuteDynamicCode/DynamicCompilation/SharedRoslynCompilerWorkerHost.cs",
            "Packages/src/Editor/ToolContracts/EditorFrameWaiter.cs",
            "Packages/src/Editor/FirstPartyTools/Common/InputRecording/InputRecorder.cs",
            "Packages/src/Editor/FirstPartyTools/RecordInput/Application/RecordingsApplicationFacade.cs",
            "Packages/src/Editor/FirstPartyTools/Common/InputRecording/InputReplayer.cs",
            "Packages/src/Editor/FirstPartyTools/SimulateKeyboard/Application/KeyboardKeyState.cs",
            "Packages/src/Editor/FirstPartyTools/SimulateMouseInput/Application/MouseInputState.cs",
            "Packages/src/Editor/FirstPartyTools/SimulateMouseUi/Application/MouseDragState.cs",
            "Packages/src/Editor/FirstPartyTools/Common/Overlay/OverlayCanvasFactory.cs",
            "Packages/src/Editor/FirstPartyTools/Common/InputSystem/InputStateChangeApplier.cs",
            "Packages/src/Editor/ToolContracts/MainThreadSwitcher.cs",
            "Packages/src/Editor/ToolContracts/MainThreadWaitObservation.cs",
            "Packages/src/Editor/ToolContracts/VibeLogger.cs",
            "Packages/src/Editor/Application/UnityCliLoopServerApplicationService.cs",
            "Packages/src/Editor/Domain/UnityCliLoopSessionFlagsFacade.cs",
            "Packages/src/Editor/Domain/UnityCliLoopCompileResultSessionRepositoryFacade.cs",
            "Packages/src/Editor/Domain/UnityCliLoopPendingCompileSessionRepositoryFacade.cs",
            "Packages/src/Editor/Domain/UnityCliLoopCompileSessionLifecycleFacade.cs",
            "Packages/src/Editor/Domain/UnityCliLoopRunTestsSessionRepositoryFacade.cs",
            "Packages/src/Runtime/RecordInput/RecordInputOverlayState.cs",
            "Packages/src/Runtime/ReplayInput/ReplayInputOverlayState.cs",
            "Packages/src/Runtime/SimulateKeyboard/SimulateKeyboardOverlayState.cs",
            "Packages/src/Runtime/SimulateMouseInput/SimulateMouseInputOverlayState.cs",
            "Packages/src/Runtime/SimulateMouseUi/SimulateMouseUiOverlayState.cs"
        };

        private static readonly string[] PublicContractPaths = new string[]
        {
            "Packages/src/Editor/ToolContracts/UnityCliLoopToolResponse.cs"
        };

        private static readonly string[] InstanceServicePaths = new string[]
        {
            "Packages/src/Editor/Application/SessionRecoveryService.cs",
            "Packages/src/Editor/Application/UseCases/SkillSetupUseCase.cs",
            "Packages/src/Editor/Domain/UnityCliLoopCompileSessionLifecycleService.cs",
            "Packages/src/Editor/Infrastructure/Server/DomainReloadDetectionFileService.cs",
            "Packages/src/Editor/FirstPartyTools/ExecuteDynamicCode/DynamicCompilation/SharedRoslynCompilerWorkerSession.cs"
        };

        private static readonly string[] AsyncCancellationTokenGuardPaths = new string[]
        {
            "Packages/src/Editor/Infrastructure/SkillSetup/ToolSkillSynchronizer.cs",
            "Packages/src/Editor/Presentation/Setup/SetupWizardWindow.cs",
            "Packages/src/Editor/FirstPartyTools/SimulateMouseInput/SimulateMouseInputUseCase.cs",
            "Packages/src/Editor/FirstPartyTools/SimulateMouseInput/MouseInputMainThreadCleanup.cs",
            "Packages/src/Editor/FirstPartyTools/SimulateMouseInput/MouseInputPressActionExecutor.cs",
            "Packages/src/Editor/FirstPartyTools/SimulateMouseInput/MouseInputMotionActionExecutor.cs",
            "Packages/src/Editor/FirstPartyTools/SimulateKeyboard/SimulateKeyboardUseCase.cs",
            "Packages/src/Editor/FirstPartyTools/SimulateKeyboard/KeyboardInputMainThreadCleanup.cs",
            "Packages/src/Editor/FirstPartyTools/SimulateKeyboard/KeyboardInputActionExecutor.cs",
            "Packages/src/Editor/FirstPartyTools/ExecuteDynamicCode/DynamicCodeMissingReturnRetryPolicy.cs",
            "Packages/src/Editor/Infrastructure/Server/UnityCliLoopServerRecoveryExecutor.cs",
            "Packages/src/Editor/Infrastructure/ThirdPartyToolMigration/ThirdPartyToolMigrationFastFirstPartyScreenshotRequirementCollector.cs"
        };

        private static readonly Dictionary<string, string[]> OverloadGuardMethodsByPath = new Dictionary<string, string[]>
        {
            {
                "Packages/src/Editor/FirstPartyTools/Compile/CompileController.cs",
                new[] { "TryCompileAsync" }
            },
            {
                "Packages/src/Editor/Infrastructure/CLI/NativeCliCommandBuilder.cs",
                new[] { "BuildRemoteInstallCommand", "BuildInstallCommandWithPackagePath" }
            },
            {
                "Packages/src/Editor/Infrastructure/SkillSetup/SkillInstallLayout.cs",
                new[] { "HasInstalledSkillsInAnyLayout", "HasInstalledSkillsForLayout" }
            },
            {
                "Packages/src/Editor/Infrastructure/SkillSetup/SkillInstallationDetector.cs",
                new[] { "AreSkillsInstalledInAnyLayout", "AreSkillsInstalledForLayout" }
            },
            {
                "Packages/src/Editor/Presentation/UnityCliLoopSettingsSkillsPresenter.cs",
                new[] { "HandleInstallSkills", "HandleInstallAllSkills" }
            }
        };

        private static readonly Regex DirectMutableStaticFieldPattern = new Regex(
            @"\b(private|internal|public|protected)\s+static\s+(?!readonly\b)(?!event\b)(?!extern\b)[^(\r\n;=]*[;=]",
            RegexOptions.Compiled);

        private static readonly Regex ReadonlyMutableStaticFieldPattern = new Regex(
            @"\b(private|internal|public|protected)\s+static\s+readonly\s+([^;=]+)",
            RegexOptions.Compiled);

        private static readonly Regex DirectStaticEventPattern = new Regex(
            @"\b(private|internal|public|protected)\s+static\s+event\b",
            RegexOptions.Compiled);

        private static readonly Regex StaticClassPattern = new Regex(
            @"\b(public|internal|private|protected)\s+static\s+class\b",
            RegexOptions.Compiled);

        private static readonly Regex DiscardedMainThreadTimerTaskPattern = new Regex(
            @"_\s*=\s*TimerDelay\.WaitThenExecuteOnMainThread",
            RegexOptions.Compiled);

        private static readonly Regex AllowedStaticIdentifierPattern = new Regex(
            @"\b(ServiceValue|RepositoryValue|RegistryValue|RegisteredUseCase)\b",
            RegexOptions.Compiled);

        private static readonly Regex AsyncMethodSignaturePattern = new Regex(
            @"\b(?:(?:private|internal|public|protected)\s+)?(?:static\s+)?async\s+(?:void|Task(?:<[^()\n]+>)?)\s+([A-Za-z_][A-Za-z0-9_]*)\s*(?:<[^()\n]+>)?\s*\(([^)]*)\)",
            RegexOptions.Compiled | RegexOptions.Singleline);

        private static readonly Regex CancellationTokenCtParameterPattern = new Regex(
            @"\bCancellationToken\s+ct\b",
            RegexOptions.Compiled);

        [Test]
        public void MigratedFacadeFiles_WhenScanned_DoNotOwnMutableStaticState()
        {
            // Tests that migrated facades keep state inside instance services instead of direct static fields.
            List<string> violations = FindMutableStaticFieldViolations();

            Assert.That(violations, Is.Empty, string.Join("\n", violations));
        }

        [Test]
        public void ProductionSources_WhenScanned_DoNotDeclareStaticEvents()
        {
            // Tests that static entrypoints do not hide event subscription lifetimes.
            List<string> violations = FindDirectStaticEventViolations();

            Assert.That(violations, Is.Empty, string.Join("\n", violations));
        }

        [Test]
        public void PublicContracts_WhenScanned_DoNotOwnMutableStaticState()
        {
            // Tests that extension-facing contracts do not share mutable state across tool responses.
            List<string> violations = FindMutableStaticFieldViolations(PublicContractPaths);

            Assert.That(violations, Is.Empty, string.Join("\n", violations));
        }

        [Test]
        public void InstanceServices_WhenScanned_AreNotStaticClasses()
        {
            // Tests that migrated services stay instance-owned instead of sliding back into static services.
            List<string> violations = FindStaticClassViolations(InstanceServicePaths);

            Assert.That(violations, Is.Empty, string.Join("\n", violations));
        }

        [Test]
        public void RefactorTargets_WhenDeclaringAsyncMethods_RequireCancellationTokenCt()
        {
            // Tests that R2-5 refactor targets do not add async methods without the standard ct parameter.
            List<string> violations = FindAsyncMethodsWithoutCancellationTokenCt();

            Assert.That(violations, Is.Empty, string.Join("\n", violations));
        }

        [Test]
        public void RefactorTargets_WhenScanned_DoNotDeclareTargetedOverloads()
        {
            // Tests that R2-7 refactor targets keep behavior variants in explicitly named methods.
            List<string> violations = FindTargetedOverloadViolations();

            Assert.That(violations, Is.Empty, string.Join("\n", violations));
        }

        [Test]
        public void CancellationTokenCtParameterPattern_WhenNameOnlyStartsWithCt_DoesNotMatch()
        {
            // Tests that the async guard requires the exact ct parameter name.
            Assert.That(CancellationTokenCtParameterPattern.IsMatch("CancellationToken ct"), Is.True);
            Assert.That(CancellationTokenCtParameterPattern.IsMatch("CancellationToken cts"), Is.False);
        }

        [Test]
        public void AsyncMethodSignaturePattern_WhenVisibilityIsImplicitAndReturnTypeIsNestedGeneric_Matches()
        {
            // Tests that the async guard does not skip implicit-private methods or nested generic Task returns.
            string source = "async Task<List<string>> LoadAsync<T>(CancellationToken ct) => new List<string>();";
            Match match = AsyncMethodSignaturePattern.Match(source);

            Assert.That(match.Success, Is.True);
            Assert.That(match.Groups[1].Value, Is.EqualTo("LoadAsync"));
            Assert.That(match.Groups[2].Value, Is.EqualTo("CancellationToken ct"));
        }

        [Test]
        public void MutableStaticFieldLine_WhenInitializerUsesTargetTypedNew_IsReported()
        {
            // Tests that the guard catches mutable static fields even when the initializer contains new().
            string line = "private static List<int> Cache = new();";
            bool isViolation =
                !IsAllowedStaticLine(line)
                && (DirectMutableStaticFieldPattern.IsMatch(line)
                    || ReadonlyMutableStaticFieldPattern.IsMatch(line));

            Assert.That(isViolation, Is.True);
        }

        [Test]
        public void MutableStaticFieldLine_WhenIdentifierOnlyContainsAllowedName_IsReported()
        {
            // Tests that the allowlist only accepts exact static facade backing-field identifiers.
            string line = "private static int RegisteredUseCaseCount = 0;";
            bool isViolation =
                !IsAllowedStaticLine(line)
                && DirectMutableStaticFieldPattern.IsMatch(line);

            Assert.That(isViolation, Is.True);
        }

        [Test]
        public void RecordingsApplicationFacade_WhenStartingDelayedRecording_DoesNotDiscardTimerTask()
        {
            // Tests that delayed recording observes timeout faults and keeps its countdown cleanup path reachable.
            string source = ReadSourceFile(
                "Packages/src/Editor/FirstPartyTools/RecordInput/Application/RecordingsApplicationFacade.cs");

            Assert.That(DiscardedMainThreadTimerTaskPattern.IsMatch(source), Is.False);
            Assert.That(source, Does.Contain("QueueCountdownCleanup"));
            Assert.That(source, Does.Contain("StartDelayedRecordingAsync(delayMilliseconds, generation, CancellationToken.None)"));
            Assert.That(source, Does.Contain("StartDelayedRecordingAsync(int delayMilliseconds, int generation, CancellationToken ct)"));
        }

        /// <summary>
        /// Verifies stale UI recording callbacks cannot clear a newer countdown instance.
        /// </summary>
        [Test]
        public void RecordingsDelayedStarts_WhenCallbackIsStale_DoNotClearCurrentCountdown()
        {
            string facadeSource = ReadSourceFile(
                "Packages/src/Editor/FirstPartyTools/RecordInput/Application/RecordingsApplicationFacade.cs");

            Assert.That(facadeSource, Does.Contain("if (generation != _countdownGeneration)\n            {\n                return;\n            }"));
        }

        [Test]
        public void TimerDelay_WhenMainThreadActionCompletes_CancelsTimeoutWait()
        {
            // Tests that successful posted actions do not leave the timeout timer running until expiry.
            string source = ReadSourceFile("Packages/src/Editor/ToolContracts/TimerDelay.cs");

            Assert.That(source, Does.Contain("CancellationTokenSource.CreateLinkedTokenSource(ct)"));
            Assert.That(source, Does.Contain("timeoutCancellationSource.Cancel();"));
        }

        [Test]
        public void EditorFrameWaiterManualTests_WhenWaitTimesOut_ReportFailureBeforeCompletionLogs()
        {
            // Tests that manual frame-wait checks surface timeout failures instead of silently continuing.
            string source = ReadSourceFile("Assets/Editor/EditorDelayManualTests.cs");

            Assert.That(source, Does.Contain("private static async Task WaitFramesForManualTestAsync"));
            Assert.That(source, Does.Contain("Debug.LogWarning($\"[WaitFramesForManualTestAsync] Timed out after"));
            Assert.That(source, Does.Contain("throw new TimeoutException("));
        }

        [Test]
        public void ScreenshotUseCase_WhenDestroyingTimedOutAnnotationOverlay_UsesReferenceNullCheck()
        {
            // Tests that screenshot timeout cleanup does not call UnityEngine.Object null operators off-thread.
            // Why each method is checked on its own: the render wait and the cleanup both live in
            // ScreenshotOverlayControl, so one match across the file would let either lose its reference check while
            // the other keeps one. The use case only hands the overlay over, so it has no check of its own.
            string useCaseSource = ReadSourceFile("Packages/src/Editor/FirstPartyTools/Screenshot/ScreenshotUseCase.cs");
            string overlaySource = ReadSourceFile(
                "Packages/src/Editor/FirstPartyTools/Screenshot/ScreenshotOverlayControl.cs");
            string cleanupSource = ReadMethodSource(overlaySource, "internal static void DestroyAnnotationOverlay(");
            string renderWaitSource = ReadMethodSource(
                overlaySource,
                "internal static async Task<ScreenshotResponse> WaitAfterShowingAnnotationOverlayAsync(");

            Assert.That(useCaseSource, Does.Not.Contain("annotationOverlay == null"));
            Assert.That(cleanupSource, Does.Contain("ReferenceEquals(annotationOverlay, null)"));
            Assert.That(renderWaitSource, Does.Contain("ReferenceEquals(annotationOverlay, null)"));
            Assert.That(overlaySource, Does.Not.Contain("annotationOverlay == null"));
        }

        [Test]
        public void ScreenshotUseCase_WhenWindowCaptureTimesOut_PreservesPartialScreenshots()
        {
            // Tests that window capture timeout results keep screenshots already written to disk.
            string useCaseSource = ReadSourceFile("Packages/src/Editor/FirstPartyTools/Screenshot/ScreenshotUseCase.cs");
            string resultsSource = ReadSourceFile(
                "Packages/src/Editor/FirstPartyTools/Screenshot/ScreenshotCaptureResults.cs");

            Assert.That(
                useCaseSource,
                Does.Contain(
                    "ScreenshotResponse captureTimedOut = ScreenshotCaptureResults.CreateTimedOutResult(\n"
                    + "                            \"EditorWindow capture\",\n"
                    + "                            correlationId,\n"
                    + "                            screenshots);"));
            Assert.That(resultsSource, Does.Contain("Screenshots = screenshots,"));
        }

        [Test]
        public void DynamicCodeDomainReloadWaitSignal_WhenCheckingCompileState_SwitchesToMainThreadFirst()
        {
            // Tests that timeout continuations do not read UnityEditor compile state off the editor thread.
            string source = ReadSourceFile(
                "Packages/src/Editor/FirstPartyTools/ExecuteDynamicCode/DynamicCodeDomainReloadWaitSignal.cs");
            int methodIndex = source.IndexOf(
                "public async Task<bool> ShouldWaitAsync(CancellationToken ct)",
                System.StringComparison.Ordinal);
            int mainThreadSwitchIndex = source.IndexOf(
                "await MainThreadSwitcher.SwitchToMainThread(ct);",
                methodIndex,
                System.StringComparison.Ordinal);
            int editorCompilingIndex = source.IndexOf(
                "EditorApplication.isCompiling",
                methodIndex,
                System.StringComparison.Ordinal);

            Assert.That(methodIndex, Is.GreaterThanOrEqualTo(0));
            Assert.That(mainThreadSwitchIndex, Is.GreaterThan(methodIndex));
            Assert.That(editorCompilingIndex, Is.GreaterThan(mainThreadSwitchIndex));
        }

        [Test]
        public void ExecuteDynamicCodeUseCase_WhenAwaitingWorkflow_DoesNotCaptureEditorSynchronizationContext()
        {
            // Tests that timeout-sensitive dynamic-code awaits do not capture Unity's synchronization context.
            string source = ReadSourceFile(
                "Packages/src/Editor/FirstPartyTools/ExecuteDynamicCode/ExecuteDynamicCodeUseCase.cs");
            string retryPolicySource = ReadSourceFile(
                "Packages/src/Editor/FirstPartyTools/ExecuteDynamicCode/DynamicCodeMissingReturnRetryPolicy.cs");

            Assert.That(source, Does.Contain("await WarmForegroundExecutionPathIfNeededAsync(parameters, cancellationToken)\n                    .ConfigureAwait(false);"));
            Assert.That(source, Does.Contain("await ExecuteRequestAsync(request, cancellationToken).ConfigureAwait(false);"));
            Assert.That(source, Does.Contain("await DynamicCodeMissingReturnRetryPolicy.RetryMissingReturnIfNeeded(\n                    executionResult,"));
            Assert.That(source, Does.Contain("cancellationToken).ConfigureAwait(false);"));
            Assert.That(source, Does.Contain("await _runtime.ExecuteAsync(request, cancellationToken).ConfigureAwait(false);"));
            Assert.That(source, Does.Contain("await _runtime.TryExecuteIfIdleAsync(\n                    request,\n                    cancellationToken).ConfigureAwait(false);"));
            Assert.That(
                retryPolicySource,
                Does.Contain("await executeRetryAsync(codeWithReturn, ct)\n                .ConfigureAwait(false);"));
        }

        [Test]
        public void MouseUiPressActionExecutor_WhenReturningAfterTimeout_UsesCapturedUnityObjectState()
        {
            // Tests that timeout result branches use the hit report captured before the first await, and that
            // the release decision is a captured bool, instead of UnityEngine.Object null checks after awaits.
            string source = ReadSourceFile(
                "Packages/src/Editor/FirstPartyTools/SimulateMouseUi/MouseUiPressActionExecutor.cs");
            string uguiTargetSource = ReadSourceFile(
                "Packages/src/Editor/FirstPartyTools/SimulateMouseUi/UguiPressTarget.cs");

            Assert.That(source, Does.Contain("MouseUiHitReport report = pressTarget.Report;"));
            Assert.That(uguiTargetSource, Does.Contain("bool shouldReleasePointer = resolvedTargets.RawTarget != null && resolvedTargets.Target != null;"));
            Assert.That(uguiTargetSource, Does.Contain("if (!_shouldReleasePointer)"));
            Assert.That(source, Does.Not.Contain("CreateClickResult(parameters, inputPos, pressTarget.Report)"));
            Assert.That(source, Does.Not.Contain("CreateLongPressResult(parameters, inputPos, pressTarget.Report)"));
            Assert.That(source, Does.Not.Contain("resolvedTargets.Target"));
        }

        [Test]
        public void VibeLogger_WhenCollectingEnvironmentInfo_GatesUnityEditorApiBehindMainThreadCheck()
        {
            // Tests that debug logging from timeout continuations does not read UnityEditor APIs off-thread.
            string source = ReadSourceFile("Packages/src/Editor/ToolContracts/VibeLogger.cs");
            int methodIndex = source.IndexOf("private EnvironmentInfo GetEnvironmentInfo()", System.StringComparison.Ordinal);
            int mainThreadCheckIndex = source.IndexOf("if (!IsEditorMainThread)", methodIndex, System.StringComparison.Ordinal);
            int editorApplicationIndex = source.IndexOf("EditorApplication.isCompiling", methodIndex, System.StringComparison.Ordinal);

            Assert.That(methodIndex, Is.GreaterThanOrEqualTo(0));
            Assert.That(mainThreadCheckIndex, Is.GreaterThan(methodIndex));
            Assert.That(editorApplicationIndex, Is.GreaterThan(mainThreadCheckIndex));
            Assert.That(source, Does.Contain("DOMAIN_RELOAD_STATE_UNAVAILABLE_OFF_MAIN_THREAD"));
            Assert.That(source, Does.Not.Contain("UnityEngine.Application.dataPath"));
            Assert.That(source, Does.Not.Contain("Path.Combine(_logDirectory"));
        }

        private static List<string> FindMutableStaticFieldViolations()
        {
            return FindMutableStaticFieldViolations(MigratedFacadePaths);
        }

        private static string ReadSourceFile(string relativePath)
        {
            string projectRoot = UnityCliLoopPathResolver.GetProjectRoot();
            string absolutePath = Path.Combine(projectRoot, relativePath);
            return File.ReadAllText(absolutePath);
        }

        /// <summary>
        /// Returns the source of one method, from its signature to its closing brace.
        /// </summary>
        private static string ReadMethodSource(string source, string signature)
        {
            int start = source.IndexOf(signature, System.StringComparison.Ordinal);
            Assert.That(start, Is.GreaterThanOrEqualTo(0), $"Method not found: {signature}");
            // Why this end marker: members sit at eight spaces of indentation, so the first closing brace at that
            // depth after the signature ends the method. Braces inside the method are indented further.
            int end = source.IndexOf("\n        }", start, System.StringComparison.Ordinal);
            Assert.That(end, Is.GreaterThan(start), $"End of method not found: {signature}");
            return source.Substring(start, end - start);
        }

        private static List<string> FindMutableStaticFieldViolations(string[] relativePaths)
        {
            List<string> violations = new();
            string projectRoot = UnityCliLoopPathResolver.GetProjectRoot();

            for (int pathIndex = 0; pathIndex < relativePaths.Length; pathIndex++)
            {
                string relativePath = relativePaths[pathIndex];
                string absolutePath = Path.Combine(projectRoot, relativePath);
                string[] lines = File.ReadAllLines(absolutePath);

                for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
                {
                    string line = lines[lineIndex];
                    if (IsAllowedStaticLine(line))
                    {
                        continue;
                    }

                    if (DirectMutableStaticFieldPattern.IsMatch(line)
                        || ReadonlyMutableStaticFieldPattern.IsMatch(line))
                    {
                        violations.Add($"{relativePath}:{lineIndex + 1}: {line.Trim()}");
                    }
                }
            }

            return violations;
        }

        private static List<string> FindDirectStaticEventViolations()
        {
            List<string> violations = new();
            string projectRoot = UnityCliLoopPathResolver.GetProjectRoot();
            string packagesSrcRoot = Path.Combine(projectRoot, "Packages/src");
            string[] sourcePaths = Directory.GetFiles(packagesSrcRoot, "*.cs", SearchOption.AllDirectories);

            for (int pathIndex = 0; pathIndex < sourcePaths.Length; pathIndex++)
            {
                string absolutePath = sourcePaths[pathIndex];
                string relativePath = Path.GetRelativePath(projectRoot, absolutePath);
                string[] lines = File.ReadAllLines(absolutePath);

                for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
                {
                    string line = lines[lineIndex];
                    if (DirectStaticEventPattern.IsMatch(line))
                    {
                        violations.Add($"{relativePath}:{lineIndex + 1}: {line.Trim()}");
                    }
                }
            }

            return violations;
        }

        private static List<string> FindAsyncMethodsWithoutCancellationTokenCt()
        {
            List<string> violations = new();
            string projectRoot = UnityCliLoopPathResolver.GetProjectRoot();

            for (int pathIndex = 0; pathIndex < AsyncCancellationTokenGuardPaths.Length; pathIndex++)
            {
                string relativePath = AsyncCancellationTokenGuardPaths[pathIndex];
                string absolutePath = Path.Combine(projectRoot, relativePath);
                string source = File.ReadAllText(absolutePath);
                MatchCollection matches = AsyncMethodSignaturePattern.Matches(source);
                foreach (Match match in matches)
                {
                    string parameterList = match.Groups[2].Value;
                    if (CancellationTokenCtParameterPattern.IsMatch(parameterList))
                    {
                        continue;
                    }

                    string methodName = match.Groups[1].Value;
                    int lineNumber = CountLinesBefore(source, match.Index) + 1;
                    violations.Add($"{relativePath}:{lineNumber}: {methodName}");
                }
            }

            return violations;
        }

        private static List<string> FindTargetedOverloadViolations()
        {
            List<string> violations = new();
            string projectRoot = UnityCliLoopPathResolver.GetProjectRoot();

            foreach (KeyValuePair<string, string[]> target in OverloadGuardMethodsByPath)
            {
                string absolutePath = Path.Combine(projectRoot, target.Key);
                string source = File.ReadAllText(absolutePath);
                for (int nameIndex = 0; nameIndex < target.Value.Length; nameIndex++)
                {
                    string methodName = target.Value[nameIndex];
                    Regex declarationPattern = new Regex(
                        $@"\b(?:public|internal|private|protected)\s+(?:static\s+)?(?:async\s+)?[A-Za-z0-9_<>,\.\[\]\?]+\s+{methodName}\s*\(",
                        RegexOptions.Compiled);
                    MatchCollection matches = declarationPattern.Matches(source);
                    if (matches.Count == 0)
                    {
                        violations.Add($"{target.Key}:0: missing guard target {methodName}");
                        continue;
                    }

                    if (matches.Count <= 1)
                    {
                        continue;
                    }

                    for (int matchIndex = 0; matchIndex < matches.Count; matchIndex++)
                    {
                        int lineNumber = CountLinesBefore(source, matches[matchIndex].Index) + 1;
                        violations.Add($"{target.Key}:{lineNumber}: {methodName}");
                    }
                }
            }

            return violations;
        }

        private static int CountLinesBefore(string source, int index)
        {
            int lineCount = 0;
            for (int charIndex = 0; charIndex < index; charIndex++)
            {
                if (source[charIndex] == '\n')
                {
                    lineCount++;
                }
            }

            return lineCount;
        }

        private static List<string> FindStaticClassViolations(string[] relativePaths)
        {
            List<string> violations = new();
            string projectRoot = UnityCliLoopPathResolver.GetProjectRoot();

            for (int pathIndex = 0; pathIndex < relativePaths.Length; pathIndex++)
            {
                string relativePath = relativePaths[pathIndex];
                string absolutePath = Path.Combine(projectRoot, relativePath);
                string[] lines = File.ReadAllLines(absolutePath);

                for (int lineIndex = 0; lineIndex < lines.Length; lineIndex++)
                {
                    string line = lines[lineIndex];
                    if (StaticClassPattern.IsMatch(line))
                    {
                        violations.Add($"{relativePath}:{lineIndex + 1}: {line.Trim()}");
                    }
                }
            }

            return violations;
        }

        private static bool IsAllowedStaticLine(string line)
        {
            if (line.Contains("=>"))
            {
                return true;
            }

            if (line.Contains("(") && !line.Contains("=") && !line.TrimEnd().EndsWith(";"))
            {
                return true;
            }

            return AllowedStaticIdentifierPattern.IsMatch(line);
        }
    }
}
