using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using UnityEngine;

using Mono.Cecil;
using CecilTypeAttributes = Mono.Cecil.TypeAttributes;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// End-to-end EditMode coverage for reloading several edited files of one compilation
    /// assembly in a single worker run and a single shim assembly.
    /// </summary>
    public class HotReloadCrossFileE2ETests
    {
        private const string HostFileName = "HotReloadCrossFileAddedMemberHost.cs";
        private const string CallerFileName = "HotReloadCrossFileAddedMemberCaller.cs";
        private const string CrossAssemblyFileName = "HotReloadCallSiteCrossAssemblyCaller.cs";
        private const string OtherSameAssemblyFileName = "HotReloadAddedMemberHost.cs";
        // The registry keys added members by their display label, not by the worker wire key.
        private const string HostAddedMethodLabel =
            "io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload.HotReloadCrossFileAddedMemberHost.Added()";

        private const string HostValueAnchor = "        public int Value()";
        private const string HostScaledBodyAnchor = "return factor;";
        private const string CallerCallBodyAnchor = "return host.Value();";
        private const string CallerOtherBodyAnchor = "return 7;";
        private const string CallerMemberAnchor = "        // Second editable member of this file";
        private const string CallerGatedCallBodyAnchor = "return host.Gated(1);";
        private const string CrossAssemblyBodyAnchor = "return 8;";
        private const string OtherExistingValueAnchor =
            "        public int ExistingValue()\n        {\n            return 1;\n        }";
        private const string OtherExistingValueEdited =
            "        public int ExistingValue()\n        {\n            return 2;\n        }";
        private const string OtherExistingCallerAnchor =
            "        public int ExistingCaller(int value)\n        {\n            return value;\n        }";
        private const string SiblingRebindFailedWarningNeedle =
            "pulled in to re-bind its active patches but this reload failed for it";

        private const string IntroducedTypeMetadataName = "Example.CrossFileIntroduced";

        private const string IntroducedTypeArtifactAssemblyName = "UloopCrossFileIntroducedArtifact";

        // No declaration of the type can produce this, so the record always reads as one whose
        // declaration changed - the refusal this test needs.
        private const string StaleDeclarationFingerprint =
            "0000000000000000000000000000000000000000000000000000000000000000";

        private const string IntroducedTypeDeclaration =
            "\n\nnamespace Example\n{\n    public class CrossFileIntroduced\n    {\n    }\n}\n";

        private HotReloadDomainTestScope _scope;

        [SetUp]
        public void SetUp()
        {
            _scope = new HotReloadDomainTestScope();
            HotReloadAutoRefreshHold.SyncToActiveChanges();
        }

        [TearDown]
        public void TearDown()
        {
            _scope.Dispose();
            HotReloadAutoRefreshHold.SyncToActiveChanges();
            VibeLogger.ClearMemoryLogs();
        }

        /// <summary>
        /// What: a body edited in the caller file binds to a method added in the host file within
        /// one reload, both files are applied, every outcome names the file that declares it, and
        /// the patched caller returns the value the added method produces.
        /// </summary>
        [Test]
        public async Task Run_CallerFileUsesMethodAddedInOtherFile_AppliesBothAndUpdatesRuntime()
        {
            HotReloadOrchestratorResult result = await RunPairAsync(
                "CrossFileAddedMethod",
                InsertHostMember("        public int Added()\n        {\n            return 41;\n        }\n\n"),
                ReplaceCallerBody(CallerCallBodyAnchor, "return host.Added() + 1;"));

            AssertNoFailure(result);
            AssertKind(result, HotReloadMethodOutcomeKind.Added, "Added");
            AssertKind(result, HotReloadMethodOutcomeKind.Patched, "Call");
            AssertOutcomeFilePathsMatchDeclaringFile(result);
            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost()),
                Is.EqualTo(42));
            Assert.That(new HotReloadDomainTestAccess().HasShimGeneration(HostProjectRelativePath()), Is.True);
            Assert.That(new HotReloadDomainTestAccess().HasShimGeneration(CallerProjectRelativePath()), Is.True);
            Assert.That(
                HotReloadCompositionRoot.Services.Domain.IsActiveMember(HostProjectRelativePath(), HostAddedMethodLabel),
                Is.True);
            Assert.That(
                HotReloadCompositionRoot.Services.Domain.IsActiveMember(CallerProjectRelativePath(), HostAddedMethodLabel),
                Is.False);
        }

        /// <summary>
        /// What: a field added in the host file is readable and writable from the caller file's
        /// edited body within one reload, the field survives across calls, and the run reports
        /// that one added field once.
        /// </summary>
        [Test]
        public async Task Run_CallerFileUsesFieldAddedInOtherFile_AppliesBothAndUpdatesRuntime()
        {
            HotReloadOrchestratorResult result = await RunPairAsync(
                "CrossFileAddedField",
                InsertHostMember("        public int Counter;\n\n"),
                ReplaceCallerBody(
                    CallerCallBodyAnchor,
                    "host.Counter += 1;\n            return host.Counter + 40;"));

            AssertNoFailure(result);
            AssertKind(result, HotReloadMethodOutcomeKind.Patched, "Call");
            HotReloadCrossFileAddedMemberCaller caller = new HotReloadCrossFileAddedMemberCaller();
            HotReloadCrossFileAddedMemberHost host = new HotReloadCrossFileAddedMemberHost();
            Assert.That(caller.Call(host), Is.EqualTo(41));
            Assert.That(caller.Call(host), Is.EqualTo(42));
            Assert.That(
                HotReloadCompositionRoot.Services.Domain.GetAddedFieldsForType(
                    typeof(HotReloadCrossFileAddedMemberHost).FullName),
                Is.EqualTo(new[] { "Counter" }));
            Assert.That(result.AddedFields, Has.Length.EqualTo(1));
            Assert.That(result.AddedFields[0], Does.Contain("Counter"));
            Assert.That(CountAddedFieldsLifetimeWarnings(result), Is.EqualTo(1));
        }

        /// <summary>
        /// What: calling a method that only an unedited sibling file would declare still fails,
        /// because a member the reload does not carry cannot be emitted into the shim.
        /// </summary>
        [Test]
        public async Task Run_CallerFileOnly_WithoutHostFile_FailsWithNewMemberHint()
        {
            string callerPath = FixturePath(CallerFileName);

            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { callerPath },
                HotReloadTestSourceWriter.WriteEditedSource(
                    "CrossFileCallerOnly.cs",
                    ReplaceCallerBody(CallerCallBodyAnchor, "return host.Added() + 1;")),
                CancellationToken.None);

            HotReloadMethodOutcome failure = FindOutcome(result, HotReloadMethodOutcomeKind.Failed, "Call");
            Assert.That(failure.Reason, Does.Contain(HotReloadConstants.NewMemberCompileHint));
        }

        /// <summary>
        /// What: an auto-property added in the host file is readable and writable from the caller
        /// file's edited body within one reload, its backing value survives across calls because
        /// it lives in the added-field store, and the run reports that one added field once.
        /// </summary>
        [Test]
        public async Task Run_CallerFileUsesAutoPropertyAddedInOtherFile_AppliesAndRoundTripsValue()
        {
            HotReloadOrchestratorResult result = await RunPairAsync(
                "CrossFileAddedAutoProperty",
                InsertHostMember("        public int Count { get; set; }\n\n"),
                ReplaceCallerBody(
                    CallerCallBodyAnchor,
                    "host.Count = host.Count + 1;\n            return host.Count + 40;"));

            AssertNoFailure(result);
            AssertKind(result, HotReloadMethodOutcomeKind.Patched, "Call");
            AssertKind(result, HotReloadMethodOutcomeKind.Added, "get_Count");
            AssertKind(result, HotReloadMethodOutcomeKind.Added, "set_Count");
            HotReloadCrossFileAddedMemberCaller caller = new HotReloadCrossFileAddedMemberCaller();
            HotReloadCrossFileAddedMemberHost host = new HotReloadCrossFileAddedMemberHost();

            // Why two calls on the same host: only a value that outlives the call proves the
            // accessors read and write the store rather than transient state.
            Assert.That(caller.Call(host), Is.EqualTo(41));
            Assert.That(caller.Call(host), Is.EqualTo(42));
            Assert.That(
                HotReloadCompositionRoot.Services.Domain.GetAddedFieldsForType(
                    typeof(HotReloadCrossFileAddedMemberHost).FullName),
                Is.EqualTo(new[] { "Count" }));
            Assert.That(result.AddedFields, Has.Length.EqualTo(1));
            Assert.That(result.AddedFields[0], Does.Contain("Count"));
            Assert.That(CountAddedFieldsLifetimeWarnings(result), Is.EqualTo(1));
        }

        /// <summary>
        /// A bodied property added in the host file is callable from the patched sibling and
        /// reaches the host's compiled private state through accessor delegates.
        /// </summary>
        [Test]
        public async Task Run_CallerFileUsesBodiedPropertyAddedInOtherFile_AppliesAndRoundTripsValue()
        {
            HotReloadOrchestratorResult result = await RunPairAsync(
                "CrossFileAddedBodiedProperty",
                InsertHostMember(
                    "        public int Stored\n        {\n            get => _stored;\n"
                    + "            set => _stored = value;\n        }\n\n"),
                ReplaceCallerBody(
                    CallerCallBodyAnchor,
                    "host.Stored = 3;\n            return host.Stored + 1;"));

            AssertNoFailure(result);
            AssertKind(result, HotReloadMethodOutcomeKind.Patched, "Call");
            AssertKind(result, HotReloadMethodOutcomeKind.Added, "get_Stored");
            AssertKind(result, HotReloadMethodOutcomeKind.Added, "set_Stored");
            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost()),
                Is.EqualTo(4));
        }

        /// <summary>
        /// What: a compile error in one file of the group takes down only that file — its other
        /// edited method reports the file-atomic skip and it starts no generation — while the
        /// healthy sibling file is applied and its runtime is updated.
        /// </summary>
        [Test]
        public async Task Run_TwoFilesOneHasCompileError_AppliesHealthyFileAndFailsOnlyBrokenFile()
        {
            string callerSource = ReplaceCallerBody(
                CallerCallBodyAnchor,
                "int broken = \"not an int\";\n            return broken;");
            callerSource = ReplaceInSource(callerSource, CallerOtherBodyAnchor, "return 8;");

            HotReloadOrchestratorResult result = await RunPairAsync(
                "CrossFileBrokenCaller",
                ReplaceHostBody(HostScaledBodyAnchor, "return factor + 100;"),
                callerSource);

            AssertKind(result, HotReloadMethodOutcomeKind.Patched, "Scaled");
            HotReloadMethodOutcome failure = FindOutcome(result, HotReloadMethodOutcomeKind.Failed, "Call");
            HotReloadMethodOutcome atomicSkip = FindOutcome(result, HotReloadMethodOutcomeKind.Skipped, "Other");
            Assert.That(atomicSkip.Reason, Is.EqualTo(HotReloadConstants.AtomicFileSkipReason));
            Assert.That(failure.FilePath, Is.EqualTo(FixturePath(CallerFileName)));
            Assert.That(atomicSkip.FilePath, Is.EqualTo(FixturePath(CallerFileName)));
            Assert.That(new HotReloadCrossFileAddedMemberHost().Scaled(1), Is.EqualTo(101));
            Assert.That(new HotReloadDomainTestAccess().HasShimGeneration(HostProjectRelativePath()), Is.True);
            Assert.That(new HotReloadDomainTestAccess().HasShimGeneration(CallerProjectRelativePath()), Is.False);
        }

        /// <summary>
        /// What: when the file that declares an added method fails to compile, the sibling file's
        /// body that calls it is skipped as an isolated added-method caller instead of being
        /// reported as one more file-atomic skip, and nothing of the reload is applied because
        /// the surviving file's only edited body was that caller.
        /// </summary>
        [Test]
        public async Task Run_TwoFilesBrokenFileDeclaresAddedMethodUsedByOther_SkipsCallerBodyAndAppliesNothing()
        {
            string hostSource = InsertHostMember(
                "        public int Added()\n        {\n            return 41;\n        }\n\n");
            hostSource = ReplaceInSource(
                hostSource,
                "return 1;",
                "int broken = \"not an int\";\n            return broken;");
            hostSource = ReplaceInSource(hostSource, HostScaledBodyAnchor, "return factor + 5;");

            HotReloadOrchestratorResult result = await RunPairAsync(
                "CrossFileBrokenHostAddedMethod",
                hostSource,
                ReplaceCallerBody(CallerCallBodyAnchor, "return host.Added() + 1;"));

            FindOutcome(result, HotReloadMethodOutcomeKind.Failed, "Value");
            HotReloadMethodOutcome hostSkip = FindOutcome(result, HotReloadMethodOutcomeKind.Skipped, "Scaled");
            Assert.That(hostSkip.Reason, Is.EqualTo(HotReloadConstants.AtomicFileSkipReason));
            HotReloadMethodOutcome callerSkip = FindOutcome(result, HotReloadMethodOutcomeKind.Skipped, "Call(");
            Assert.That(
                callerSkip.Reason,
                Is.EqualTo(
                    string.Format(
                        HotReloadConstants.UnappliedAddedMethodCallerSkipReasonFormat,
                        typeof(HotReloadCrossFileAddedMemberHost).FullName + ".Added()")));
            Assert.That(callerSkip.Reason, Does.Not.Contain("Failed row"));
            Assert.That(callerSkip.FilePath, Is.EqualTo(FixturePath(CallerFileName)));
            AssertNothingApplied(result);
        }

        /// <summary>
        /// What: when the file that declares added method A fails to compile, the sibling file's
        /// added method B that calls A and the existing body C that calls only B are both skipped
        /// as isolated added-method callers, while an independent edit in the sibling file is
        /// still applied.
        /// </summary>
        [Test]
        public async Task Run_BrokenFileDeclaresAddedMethod_SkipsTransitiveCallerInSiblingFile()
        {
            string callerSource = InsertCallerMember(
                "        public int AddedRelay(HotReloadCrossFileAddedMemberHost host)\n        {\n            return host.Added();\n        }\n\n");
            callerSource = ReplaceInSource(callerSource, CallerCallBodyAnchor, "return AddedRelay(host);");
            callerSource = ReplaceInSource(callerSource, CallerOtherBodyAnchor, "return 8;");

            HotReloadOrchestratorResult result = await RunPairAsync(
                "CrossFileBrokenHostTransitive",
                BrokenHostDeclaringAdded(),
                callerSource);

            AssertOnlyFailureIsBrokenHostValue(result);
            AssertIsolatedCallerSkip(result, "AddedRelay", "Added", FixturePath(CallerFileName));
            AssertIsolatedCallerSkip(result, "Call(", "AddedRelay", FixturePath(CallerFileName));
            AssertKind(result, HotReloadMethodOutcomeKind.Patched, "Other");
            Assert.That(new HotReloadCrossFileAddedMemberCaller().Other(), Is.EqualTo(8));
        }

        /// <summary>
        /// What: when the file that declares added method A fails to compile, a two-hop chain of
        /// added methods in a sibling file (Outer calls Mid, Mid calls A) and the existing body
        /// that calls Outer are all skipped as isolated added-method callers.
        /// </summary>
        [Test]
        public async Task Run_BrokenFileDeclaresAddedMethod_SkipsTwoHopCallerChainInSiblingFile()
        {
            // Why the public same-assembly host and not the caller fixture: the caller type is
            // internal, and the worker refuses one of its added methods calling another for that
            // reason before the isolation retry this test covers ever runs.
            string siblingSource = ReplaceInSource(
                ReadFixture(OtherSameAssemblyFileName),
                OtherExistingCallerAnchor,
                "        public int ExistingCaller(int value)\n        {\n            return AddedOuter(value);\n        }\n\n"
                + "        public int AddedMid(int value)\n        {\n            return new HotReloadCrossFileAddedMemberHost().Added() + value;\n        }\n\n"
                + "        public int AddedOuter(int value)\n        {\n            return AddedMid(value);\n        }");
            string hostPath = FixturePath(HostFileName);
            string siblingPath = FixturePath(OtherSameAssemblyFileName);

            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath, siblingPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "CrossFileBrokenHostTwoHopHost.cs",
                        BrokenHostDeclaringAdded()),
                    [siblingPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "CrossFileBrokenHostTwoHopSibling.cs",
                        siblingSource)
                });

            AssertOnlyFailureIsBrokenHostValue(result);
            AssertIsolatedCallerSkip(result, "AddedMid", "Added", siblingPath);
            AssertIsolatedCallerSkip(result, "AddedOuter", "AddedMid", siblingPath);
            AssertIsolatedCallerSkip(result, "ExistingCaller", "AddedOuter", siblingPath);
            AssertNothingApplied(result);
        }

        /// <summary>
        /// What: two edited files of different compilation assemblies are processed as separate
        /// groups, so both are applied in one run and a compile error in one of them leaves the
        /// other applied.
        /// </summary>
        [Test]
        public async Task Run_TwoFilesDifferentAssemblies_ProcessedAsSeparateGroups()
        {
            string hostPath = FixturePath(HostFileName);
            string crossAssemblyPath = CrossAssemblyFixturePath();
            string crossAssemblyOnDisk = File.ReadAllText(crossAssemblyPath);

            HotReloadOrchestratorResult applied = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath, crossAssemblyPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "CrossAssemblyGroupHost.cs",
                        ReplaceHostBody(HostScaledBodyAnchor, "return factor + 200;")),
                    [crossAssemblyPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "CrossAssemblyGroupCaller.cs",
                        ReplaceInSource(crossAssemblyOnDisk, CrossAssemblyBodyAnchor, "return 9;"))
                });

            AssertNoFailure(applied);
            AssertKind(applied, HotReloadMethodOutcomeKind.Patched, "Scaled");
            AssertKind(applied, HotReloadMethodOutcomeKind.Patched, "CalledFromCrossAssembly");

            HotReloadCompositionRoot.Services.Patcher.RevertAll();
            HotReloadAutoRefreshHold.SyncToActiveChanges();

            HotReloadOrchestratorResult isolated = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath, crossAssemblyPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "CrossAssemblyGroupHostHealthy.cs",
                        ReplaceHostBody(HostScaledBodyAnchor, "return factor + 300;")),
                    [crossAssemblyPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "CrossAssemblyGroupCallerBroken.cs",
                        ReplaceInSource(
                            crossAssemblyOnDisk,
                            CrossAssemblyBodyAnchor,
                            "int broken = \"not an int\";\n            return broken;"))
                });

            AssertKind(isolated, HotReloadMethodOutcomeKind.Patched, "Scaled");
            HotReloadMethodOutcome failure =
                FindOutcome(isolated, HotReloadMethodOutcomeKind.Failed, "CalledFromCrossAssembly");
            Assert.That(failure.FilePath, Is.EqualTo(crossAssemblyPath));
            Assert.That(new HotReloadCrossFileAddedMemberHost().Scaled(1), Is.EqualTo(301));
        }

        /// <summary>
        /// What: an unchanged host that already carries an added method is re-applied together
        /// with an edited caller in the same reload, so the caller binds to the host shim
        /// instead of failing, and the host Added row is not AlreadyActive.
        /// </summary>
        [Test]
        public async Task Run_UnchangedHostWithActiveAddedMethod_AndEditedCaller_RebindsCallerToHostShim()
        {
            string hostSource = InsertHostMember(
                "        public int Added()\n        {\n            return 5;\n        }\n\n");
            await RunPairAsync(
                "RebindT1",
                hostSource,
                ReplaceCallerBody(CallerCallBodyAnchor, "return host.Added();"));
            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost()),
                Is.EqualTo(5));

            string hostPath = FixturePath(HostFileName);
            string callerPath = FixturePath(CallerFileName);
            HotReloadOrchestratorResult second = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath, callerPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "RebindT1Host.cs",
                        hostSource),
                    [callerPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "RebindT1CallerEdited.cs",
                        ReplaceCallerBody(CallerCallBodyAnchor, "return host.Added() + 2;"))
                });

            AssertNoFailure(second);
            AssertKind(second, HotReloadMethodOutcomeKind.Patched, "Call");
            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost()),
                Is.EqualTo(7));
            AssertHostAddedIsAppliedNotAlreadyActive(second);
        }

        /// <summary>
        /// What: re-editing only the host added-method body re-applies an unchanged caller that
        /// was not in files, so the caller binds to the new shim and the run warns that it
        /// was re-applied.
        /// </summary>
        [Test]
        public async Task Run_HostAddedMethodBodyReedited_WithoutCallerInFiles_ReappliesCallerAgainstNewShim()
        {
            string firstHostSource = InsertHostMember(
                "        public int Added()\n        {\n            return 5;\n        }\n\n");
            string firstCallerSource = ReplaceCallerBody(CallerCallBodyAnchor, "return host.Added();");
            string hostPath = FixturePath(HostFileName);
            string callerPath = FixturePath(CallerFileName);
            string firstCallerEditPath = HotReloadTestSourceWriter.WriteEditedSource(
                "RebindT2Caller.cs",
                firstCallerSource);

            await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath, callerPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "RebindT2Host.cs",
                        firstHostSource),
                    [callerPath] = firstCallerEditPath
                });
            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost()),
                Is.EqualTo(5));

            HotReloadOrchestratorResult second = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "RebindT2HostReedited.cs",
                        InsertHostMember(
                            "        public int Added()\n        {\n            return 6;\n        }\n\n")),
                    [callerPath] = firstCallerEditPath
                });

            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost()),
                Is.EqualTo(6));
            AssertWarningContains(second, CallerProjectRelativePath(), "re-applied");
            FindOutcomeForFile(
                second,
                CallerProjectRelativePath(),
                HotReloadMethodOutcomeKind.Patched,
                "Call");
            Assert.That(
                second.ReappliedSiblingPaths,
                Is.EquivalentTo(new[] { CallerProjectRelativePath() }));
        }

        /// <summary>
        /// What: passing the same host path twice opens two groups, but an active unchanged
        /// caller is re-applied only with the last group, so it appears once.
        /// </summary>
        [Test]
        public async Task Run_SameHostPassedTwice_WithActiveCaller_ReappliesCallerOnce()
        {
            string firstHostSource = InsertHostMember(
                "        public int Added()\n        {\n            return 5;\n        }\n\n");
            string firstCallerSource = ReplaceCallerBody(CallerCallBodyAnchor, "return host.Added();");
            string hostPath = FixturePath(HostFileName);
            string callerPath = FixturePath(CallerFileName);
            string firstCallerEditPath = HotReloadTestSourceWriter.WriteEditedSource(
                "RebindDupCaller.cs",
                firstCallerSource);

            await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath, callerPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "RebindDupHost.cs",
                        firstHostSource),
                    [callerPath] = firstCallerEditPath
                });
            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost()),
                Is.EqualTo(5));

            HotReloadOrchestratorResult second = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath, hostPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "RebindDupHostReedited.cs",
                        InsertHostMember(
                            "        public int Added()\n        {\n            return 6;\n        }\n\n")),
                    [callerPath] = firstCallerEditPath
                });

            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost()),
                Is.EqualTo(6));
            Assert.That(
                CountOutcomesForFile(second, CallerProjectRelativePath()),
                Is.EqualTo(1),
                "Caller must be re-applied once.\n" + FormatOutcomes(second));
            FindOutcomeForFile(
                second,
                CallerProjectRelativePath(),
                HotReloadMethodOutcomeKind.Patched,
                "Call");
            Assert.That(
                CountWarningsContaining(second, "re-applied"),
                Is.EqualTo(1),
                string.Join("\n", second.Warnings));
        }

        /// <summary>
        /// What: a caller whose source changed since it was applied is left on the previous
        /// shim and the run warns that it was not re-applied.
        /// </summary>
        [Test]
        public async Task Run_HostReedited_WhenCallerChangedSinceApply_LeavesCallerAndWarns()
        {
            string firstHostSource = InsertHostMember(
                "        public int Added()\n        {\n            return 5;\n        }\n\n");
            string firstCallerSource = ReplaceCallerBody(CallerCallBodyAnchor, "return host.Added();");
            string hostPath = FixturePath(HostFileName);
            string callerPath = FixturePath(CallerFileName);

            await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath, callerPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "RebindChangedCallerHost.cs",
                        firstHostSource),
                    [callerPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "RebindChangedCaller.cs",
                        firstCallerSource)
                });
            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost()),
                Is.EqualTo(5));

            HotReloadOrchestratorResult second = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "RebindChangedCallerHostReedited.cs",
                        InsertHostMember(
                            "        public int Added()\n        {\n            return 6;\n        }\n\n")),
                    [callerPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "RebindChangedCallerDiverged.cs",
                        ReplaceCallerBody(CallerCallBodyAnchor, "return host.Added() + 100;"))
                });

            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost()),
                Is.EqualTo(5));
            AssertWarningContains(second, CallerProjectRelativePath(), "changed since");
            Assert.That(second.SiblingWarnings, Has.Exactly(1).Contains("changed since"));
            Assert.That(
                CountOutcomesForFile(second, CallerProjectRelativePath()),
                Is.EqualTo(0),
                "Changed caller must not appear in outcomes.\n" + FormatOutcomes(second));
        }

        /// <summary>
        /// What: a later all-unchanged group of the same assembly does not steal last-group
        /// sibling rebind from the last group that actually processes files.
        /// </summary>
        [Test]
        public async Task Run_LastProcessedGroupRebindsSibling_WhenLaterSameAssemblyGroupIsAllUnchanged()
        {
            string firstHostSource = InsertHostMember(
                "        public int Added()\n        {\n            return 5;\n        }\n\n");
            string firstCallerSource = ReplaceCallerBody(CallerCallBodyAnchor, "return host.Added();");
            string hostPath = FixturePath(HostFileName);
            string callerPath = FixturePath(CallerFileName);
            string otherPath = FixturePath(OtherSameAssemblyFileName);
            string otherOnDisk = ReadFixture(OtherSameAssemblyFileName);
            string otherEdited = ReplaceInSource(
                otherOnDisk,
                OtherExistingValueAnchor,
                OtherExistingValueEdited);
            string firstCallerEditPath = HotReloadTestSourceWriter.WriteEditedSource(
                "RebindLastProcessedCaller.cs",
                firstCallerSource);
            string otherEditPath = HotReloadTestSourceWriter.WriteEditedSource(
                "RebindLastProcessedOther.cs",
                otherEdited);

            await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath, callerPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "RebindLastProcessedHost.cs",
                        firstHostSource),
                    [callerPath] = firstCallerEditPath
                });
            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost()),
                Is.EqualTo(5));

            HotReloadOrchestratorResult activateOther = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { otherPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [otherPath] = otherEditPath
                });
            AssertNoFailure(activateOther);

            HotReloadOrchestratorResult second = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { otherPath, hostPath, otherPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [otherPath] = otherEditPath,
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "RebindLastProcessedHostReedited.cs",
                        InsertHostMember(
                            "        public int Added()\n        {\n            return 6;\n        }\n\n")),
                    [callerPath] = firstCallerEditPath
                });

            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost()),
                Is.EqualTo(6));
            Assert.That(
                CountOutcomesForFile(second, CallerProjectRelativePath()),
                Is.EqualTo(1),
                "Caller must be re-applied once.\n" + FormatOutcomes(second));
            Assert.That(
                CountWarningsContaining(second, "re-applied"),
                Is.EqualTo(1),
                string.Join("\n", second.Warnings));
            List<HotReloadMethodOutcome> otherOutcomes = CollectOutcomesForFileName(
                second,
                OtherSameAssemblyFileName);
            Assert.That(otherOutcomes.Count, Is.GreaterThan(0), FormatOutcomes(second));
            Assert.That(
                otherOutcomes.Exists(outcome =>
                    outcome.Kind == HotReloadMethodOutcomeKind.Patched
                    || outcome.Kind == HotReloadMethodOutcomeKind.Added),
                Is.True,
                "Last processed group must apply the other fixture.\n" + FormatOutcomes(second));
        }

        /// <summary>
        /// What: a repeated unchanged path opens a later all-deferred group that still holds
        /// an active caller, so that caller is processed as Patched against the new shim
        /// instead of staying AlreadyActive on the previous one.
        /// </summary>
        [Test]
        public async Task Run_RepeatedUnchangedPathWithActiveCaller_RebindsCallerInsteadOfAlreadyActive()
        {
            string firstHostSource = InsertHostMember(
                "        public int Added()\n        {\n            return 5;\n        }\n\n");
            string firstCallerSource = ReplaceCallerBody(CallerCallBodyAnchor, "return host.Added();");
            string hostPath = FixturePath(HostFileName);
            string callerPath = FixturePath(CallerFileName);
            string otherPath = FixturePath(OtherSameAssemblyFileName);
            string otherEdited = ReplaceInSource(
                ReadFixture(OtherSameAssemblyFileName),
                OtherExistingValueAnchor,
                OtherExistingValueEdited);
            string firstCallerEditPath = HotReloadTestSourceWriter.WriteEditedSource(
                "RebindRepeatedCaller.cs",
                firstCallerSource);
            string otherEditPath = HotReloadTestSourceWriter.WriteEditedSource(
                "RebindRepeatedOther.cs",
                otherEdited);

            await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath, callerPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "RebindRepeatedHost.cs",
                        firstHostSource),
                    [callerPath] = firstCallerEditPath
                });
            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost()),
                Is.EqualTo(5));

            HotReloadOrchestratorResult activateOther = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { otherPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [otherPath] = otherEditPath
                });
            AssertNoFailure(activateOther);

            HotReloadOrchestratorResult second = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath, otherPath, otherPath, callerPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "RebindRepeatedHostReedited.cs",
                        InsertHostMember(
                            "        public int Added()\n        {\n            return 6;\n        }\n\n")),
                    [otherPath] = otherEditPath,
                    [callerPath] = firstCallerEditPath
                });

            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost()),
                Is.EqualTo(6));
            FindOutcomeForFile(
                second,
                callerPath,
                HotReloadMethodOutcomeKind.Patched,
                "Call");
            foreach (HotReloadMethodOutcome outcome in CollectOutcomesForFile(second, callerPath))
            {
                Assert.That(
                    outcome.Kind,
                    Is.Not.EqualTo(HotReloadMethodOutcomeKind.AlreadyActive),
                    "Caller must not stay AlreadyActive on the previous shim.\n"
                    + FormatOutcomes(second));
            }
        }

        /// <summary>
        /// What: an all-deferred plan that appears before the last changed plan still has its
        /// unique active caller absorbed and Patched against the new host shim.
        /// </summary>
        [Test]
        public async Task Run_EarlierAllDeferredPlanWithActiveCaller_RebindsCallerInsteadOfAlreadyActive()
        {
            string firstHostSource = InsertHostMember(
                "        public int Added()\n        {\n            return 5;\n        }\n\n");
            string firstCallerSource = ReplaceCallerBody(CallerCallBodyAnchor, "return host.Added();");
            string hostPath = FixturePath(HostFileName);
            string callerPath = FixturePath(CallerFileName);
            string otherPath = FixturePath(OtherSameAssemblyFileName);
            string otherEdited = ReplaceInSource(
                ReadFixture(OtherSameAssemblyFileName),
                OtherExistingValueAnchor,
                OtherExistingValueEdited);
            string firstCallerEditPath = HotReloadTestSourceWriter.WriteEditedSource(
                "RebindEarlierDeferredCaller.cs",
                firstCallerSource);
            string otherEditPath = HotReloadTestSourceWriter.WriteEditedSource(
                "RebindEarlierDeferredOther.cs",
                otherEdited);

            await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath, callerPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "RebindEarlierDeferredHost.cs",
                        firstHostSource),
                    [callerPath] = firstCallerEditPath
                });
            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost()),
                Is.EqualTo(5));

            HotReloadOrchestratorResult activateOther = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { otherPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [otherPath] = otherEditPath
                });
            AssertNoFailure(activateOther);

            HotReloadOrchestratorResult second = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { otherPath, callerPath, otherPath, hostPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "RebindEarlierDeferredHostReedited.cs",
                        InsertHostMember(
                            "        public int Added()\n        {\n            return 6;\n        }\n\n")),
                    [otherPath] = otherEditPath,
                    [callerPath] = firstCallerEditPath
                });

            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost()),
                Is.EqualTo(6));
            FindOutcomeForFile(
                second,
                callerPath,
                HotReloadMethodOutcomeKind.Patched,
                "Call");
            foreach (HotReloadMethodOutcome outcome in CollectOutcomesForFile(second, callerPath))
            {
                Assert.That(
                    outcome.Kind,
                    Is.Not.EqualTo(HotReloadMethodOutcomeKind.AlreadyActive),
                    "Caller must not stay AlreadyActive on the previous shim.\n"
                    + FormatOutcomes(second));
            }
        }

        /// <summary>
        /// What: a sibling pulled in to re-bind is not described as re-applied when the host
        /// shim compile fails on a broken body beside the added method; isolation reports the
        /// caller as Skipped, the live patch stays on the previous body, and the sibling gets the
        /// Skipped-only warning rather than being told the reload failed for it. The failed host
        /// keeps its earlier registration of the added method, so the caller's patch is not named
        /// as calling a retired member.
        /// </summary>
        [Test]
        public async Task Run_FailedSiblingRebindDoesNotClaimReApplied()
        {
            string firstHostSource = InsertHostMember(
                "        public int Added()\n        {\n            return 5;\n        }\n\n");
            string firstCallerSource = ReplaceCallerBody(CallerCallBodyAnchor, "return host.Added();");
            string hostPath = FixturePath(HostFileName);
            string callerPath = FixturePath(CallerFileName);
            string firstCallerEditPath = HotReloadTestSourceWriter.WriteEditedSource(
                "RebindFailedSiblingCaller.cs",
                firstCallerSource);

            await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath, callerPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "RebindFailedSiblingHost.cs",
                        firstHostSource),
                    [callerPath] = firstCallerEditPath
                });
            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost()),
                Is.EqualTo(5));

            HotReloadOrchestratorResult second = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        "RebindFailedSiblingHostBroken.cs",
                        ReplaceInSource(
                            InsertHostMember(
                                "        public int Added()\n        {\n            return 6;\n        }\n\n"),
                            "return 1;",
                            "int broken = \"not an int\";\n            return broken;")),
                    [callerPath] = firstCallerEditPath
                });

            FindOutcomeForFile(
                second,
                hostPath,
                HotReloadMethodOutcomeKind.Failed,
                ".Value(");
            HotReloadMethodOutcome callerOutcome = FindOutcomeForFile(
                second,
                CallerProjectRelativePath(),
                HotReloadMethodOutcomeKind.Skipped,
                "Call");
            AssertNamesUnappliedCallee(callerOutcome.Reason, "Added", FormatOutcomes(second));
            Assert.That(
                CountWarningsContaining(second, "re-applied"),
                Is.EqualTo(0),
                string.Join("\n", second.Warnings));
            Assert.That(
                CountWarningsContaining(second, SiblingRebindFailedWarningNeedle),
                Is.EqualTo(0),
                string.Join("\n", second.Warnings));
            Assert.That(
                second.Warnings,
                Does.Contain(
                    string.Format(
                        HotReloadConstants.ActiveSiblingRebindSkippedOnlyWarningFormat,
                        CallerProjectRelativePath())),
                string.Join("\n", second.Warnings));
            HotReloadStaleAddedMemberCallsWarnings.AssertNone(second.Warnings);
            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost()),
                Is.EqualTo(5));
        }

        /// <summary>
        /// What: an existing method of a file brought back to re-bind its active patches, whose
        /// body subscribes an added method group to an event the host added, is Skipped rather
        /// than Failed once a later reload no longer brings the host back, and its reason names
        /// the host file to pass. The host's raiser is kept Skipped (nameof of the event) so the
        /// host has nothing active and comes back only for its retry.
        /// </summary>
        [Test]
        public async Task Run_ReappliedSiblingBodyNoLongerBinds_IsSkippedAndNamesTheMissingFile()
        {
            string hostPath = FixturePath(HostFileName);
            string callerPath = FixturePath(CallerFileName);
            string otherPath = FixturePath(OtherSameAssemblyFileName);
            string callerSource = ReplaceInSource(ReadFixture(CallerFileName), CallerOtherBodyAnchor, "return 8;");
            callerSource = ReplaceInSource(callerSource, CallerCallBodyAnchor, "host.Hit += OnHit;\n            return host.Value();");
            callerSource = ReplaceInSource(callerSource, CallerMemberAnchor, "        private void OnHit()\n        {\n        }\n\n" + CallerMemberAnchor);
            Dictionary<string, string> overrides = new Dictionary<string, string>
            {
                [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                    "ReappliedUnboundHost.cs",
                    InsertHostMember(
                        "        public event System.Action Hit;\n\n        public void RaiseHit()\n        {\n            Hit?.Invoke();\n            System.Console.WriteLine(nameof(Hit));\n        }\n\n")),
                [callerPath] = HotReloadTestSourceWriter.WriteEditedSource("ReappliedUnboundCaller.cs", callerSource)
            };

            HotReloadOrchestratorResult first = await RunWithOverridesAsync(new[] { hostPath, callerPath }, overrides);
            Assert.That(
                FindOutcome(first, HotReloadMethodOutcomeKind.Skipped, ".Call(").WorkerReason?.Code,
                Is.EqualTo(HotReloadWorkerReasonCode.AddedMethodMethodGroupSubscription),
                FormatOutcomes(first));
            FindOutcome(first, HotReloadMethodOutcomeKind.Skipped, ".RaiseHit(");
            FindOutcome(first, HotReloadMethodOutcomeKind.Patched, ".Other(");
            Assert.That(CountOutcomesOfKindForFile(first, HostFileName, HotReloadMethodOutcomeKind.Patched, HotReloadMethodOutcomeKind.Added), Is.Zero, FormatOutcomes(first));

            overrides[otherPath] = HotReloadTestSourceWriter.WriteEditedSource(
                "ReappliedUnboundOther2.cs",
                ReplaceInSource(ReadFixture(OtherSameAssemblyFileName), OtherExistingValueAnchor, OtherExistingValueEdited));
            HotReloadOrchestratorResult second = await RunWithOverridesAsync(new[] { otherPath }, overrides);
            Assert.That(second.ReappliedSiblingPaths, Does.Contain(HostProjectRelativePath()), FormatOutcomes(second));
            FindOutcome(second, HotReloadMethodOutcomeKind.Skipped, ".Call(");

            overrides[otherPath] = HotReloadTestSourceWriter.WriteEditedSource(
                "ReappliedUnboundOther3.cs",
                ReplaceInSource(
                    ReadFixture(OtherSameAssemblyFileName),
                    OtherExistingValueAnchor,
                    OtherExistingValueEdited.Replace("return 2;", "return 3;")));
            HotReloadOrchestratorResult third = await RunWithOverridesAsync(new[] { otherPath }, overrides);

            Assert.That(third.ReappliedSiblingPaths, Does.Not.Contain(HostProjectRelativePath()), FormatOutcomes(third));
            Assert.That(CountOutcomesOfKindForFile(third, null, HotReloadMethodOutcomeKind.Failed), Is.Zero, FormatOutcomes(third));
            HotReloadMethodOutcome call = FindOutcome(third, HotReloadMethodOutcomeKind.Skipped, ".Call(");
            Assert.That(call.Reason, Does.Contain(HostFileName).And.Contain("uloop compile"), FormatOutcomes(third));
            FindOutcome(third, HotReloadMethodOutcomeKind.Added, ".OnHit(");
            Assert.That(CountWarningsContaining(third, SiblingRebindFailedWarningNeedle), Is.Zero, string.Join("\n", third.Warnings));
        }

        /// <summary>
        /// What: when a refused type declaration stops the reload before anything is re-applied,
        /// the sibling pulled in to re-bind its active patches is told those patches are
        /// unchanged, instead of being sent to rows this run never wrote.
        /// </summary>
        [Test]
        public async Task Run_SiblingPulledInByARefusedTypeDeclaration_SaysItsPatchesAreUnchanged()
        {
            string hostPath = FixturePath(HostFileName);
            string callerPath = FixturePath(CallerFileName);
            string callerEditPath = HotReloadTestSourceWriter.WriteEditedSource(
                "RefusedTypeSiblingCaller.cs",
                ReplaceCallerBody(CallerOtherBodyAnchor, "return 8;"));

            // Both runs happen inside one scope because the sibling warning is about a patch the
            // first run applied: a scope opened between them would put the patch in the domain it
            // replaces, and the refused run would see no active sibling at all.
            using (HotReloadCompositionRoot.BeginReplacement(HotReloadCompositionRoot.CreateProductionServices()))
            {
                try
                {
                    HotReloadOrchestratorResult patched = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                        new[] { callerPath },
                        contentPathOverride: null,
                        CancellationToken.None,
                        new Dictionary<string, string> { [callerPath] = callerEditPath });
                    FindOutcomeForFile(
                        patched,
                        callerPath,
                        HotReloadMethodOutcomeKind.Patched,
                        "Other");

                    // Arranged in this order on purpose: the type has to be active before the host
                    // declares it again, or the run would introduce it instead of refusing it.
                    string hostEditPath = HotReloadTestSourceWriter.WriteEditedSource(
                        "RefusedTypeSiblingHost.cs",
                        ReadFixture(HostFileName) + IntroducedTypeDeclaration);
                    ActivateStaleIntroducedTypeFor(hostPath);
                    HotReloadOrchestratorResult refused = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                        new[] { hostPath },
                        contentPathOverride: null,
                        CancellationToken.None,
                        new Dictionary<string, string>
                        {
                            [hostPath] = hostEditPath,
                            [callerPath] = callerEditPath
                        });

                    Assert.That(
                        CountWarningsContaining(refused, SiblingRebindFailedWarningNeedle),
                        Is.EqualTo(0),
                        string.Join("\n", refused.Warnings));
                    string stopped = string.Format(
                        HotReloadConstants.ActiveSiblingRebindSkippedWarningFormat,
                        CallerProjectRelativePath());
                    Assert.That(refused.Warnings, Does.Contain(stopped), string.Join("\n", refused.Warnings));
                    Assert.That(refused.SiblingWarnings, Is.EqualTo(new[] { stopped }));
                }
                finally
                {
                    // The patches belong to the replacement domain, and the TearDown revert runs
                    // after the scope has already put the outer domain back, which knows nothing
                    // about them and would leave them live in Harmony.
                    HotReloadCompositionRoot.Services.Patcher.RevertAll();
                }
            }
        }

        // A record for a type this domain already retains, carrying a fingerprint no declaration
        // can produce, so the reload reports the host's declaration as changed and stops.
        private static void ActivateStaleIntroducedTypeFor(string hostPath)
        {
            string projectRelativePath = HotReloadPatchTargetSupport.ToProjectRelativeScriptPath(
                HotReloadCompositionRoot.Services.PackageRootCapture,
                hostPath);
            string assemblyName = Path.GetFileNameWithoutExtension(
                UnityEditor.Compilation.CompilationPipeline.GetAssemblyNameFromScriptPath(projectRelativePath));
            string artifactPath = WriteIntroducedTypeArtifact();
            HotReloadIntroducedTypeDescriptor descriptor = new HotReloadIntroducedTypeDescriptor(
                assemblyName,
                HotReloadAssemblyMvid.Read(
                    typeof(HotReloadCrossFileE2ETests).Assembly.Location),
                IntroducedTypeMetadataName,
                projectRelativePath,
                StaleDeclarationFingerprint,
                "public class CrossFileIntroduced { }");
            HotReloadIntroducedTypeArtifact artifact = new HotReloadIntroducedTypeArtifact(
                Assembly.LoadFrom(artifactPath),
                artifactPath,
                Path.ChangeExtension(artifactPath, ".pdb"),
                new List<HotReloadIntroducedTypeDescriptor> { descriptor });
            HotReloadCompositionRoot.Services.Domain.IntroducedTypes.RegisterPrepared(artifact);
            HotReloadCompositionRoot.Services.Domain.IntroducedTypes.Activate(artifact);
        }

        // The retained assembly the record points at. Written once per session and loaded from
        // disk, because the worker resolves the record through this file and the registry
        // resolves it through the loaded assembly, and the two have to be the same identity.
        private static string WriteIntroducedTypeArtifact()
        {
            string directory = Path.Combine(
                Path.GetFullPath(Path.Combine(Application.dataPath, "..")),
                "Library",
                "UloopHotReload",
                "TestSources",
                "CrossFileIntroducedArtifact");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, IntroducedTypeArtifactAssemblyName + ".dll");
            if (File.Exists(path))
            {
                return path;
            }

            AssemblyNameDefinition assemblyNameDefinition = new AssemblyNameDefinition(
                IntroducedTypeArtifactAssemblyName,
                new Version(1, 0, 0, 0));
            using (AssemblyDefinition assembly = AssemblyDefinition.CreateAssembly(
                assemblyNameDefinition,
                IntroducedTypeArtifactAssemblyName,
                ModuleKind.Dll))
            {
                assembly.MainModule.Types.Add(
                    new TypeDefinition(
                        "Example",
                        "CrossFileIntroduced",
                        CecilTypeAttributes.Public | CecilTypeAttributes.Class,
                        assembly.MainModule.TypeSystem.Object));
                assembly.Write(path);
            }

            return path;
        }

        /// <summary>
        /// What: a caller that reaches an added host method through a compiled holder property
        /// still patches and returns the added-method value, because the worker binds that call
        /// from the metadata receiver type when GetSymbolInfo cannot.
        /// </summary>
        [Test]
        public async Task Run_CallerReachesAddedMethodThroughCompiledHolderProperty_PatchesBehavior()
        {
            HotReloadOrchestratorResult result = await RunPairAsync(
                "HolderReceiver",
                InsertHostMember("        public int Added()\n        {\n            return 5;\n        }\n\n"),
                ReplaceCallerBody("return holder.Host.Value();", "return Twice(holder.Host.Added());"));

            AssertNoFailure(result);
            Assert.That(
                new HotReloadCrossFileAddedMemberCaller().CallThroughHolder(
                    new HotReloadCrossFileAddedMemberHolder()),
                Is.EqualTo(10));
        }

        /// <summary>
        /// What: changing a method's return type is applied when its only call site was edited in
        /// another file of the same reload, because the signature-change gate sees that caller
        /// covered by this run.
        /// </summary>
        [Test]
        public async Task Run_ReturnTypeChange_CallerInOtherEditedFile_CoversGate()
        {
            HotReloadOrchestratorResult result = await RunPairAsync(
                "CrossFileReturnTypeChange",
                ReplaceInSource(
                    ReadFixture(HostFileName),
                    "public int Gated(int seed)",
                    "public long Gated(int seed)"),
                ReplaceCallerBody(CallerGatedCallBodyAnchor, "return (int)host.Gated(2);"));

            AssertNoFailure(result);
            AssertKind(result, HotReloadMethodOutcomeKind.Patched, "CallGated");
            Assert.That(
                FindReplacementOutcome(result, ".Gated(").Kind,
                Is.Not.EqualTo(HotReloadMethodOutcomeKind.Skipped),
                "The gate must treat a caller edited in the same reload as covered.\n"
                + FormatOutcomes(result));
        }

        private static async Task<HotReloadOrchestratorResult> RunPairAsync(
            string editedFileNamePrefix,
            string editedHostSource,
            string editedCallerSource)
        {
            string hostPath = FixturePath(HostFileName);
            string callerPath = FixturePath(CallerFileName);
            return await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath, callerPath },
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>
                {
                    [hostPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        editedFileNamePrefix + "Host.cs",
                        editedHostSource),
                    [callerPath] = HotReloadTestSourceWriter.WriteEditedSource(
                        editedFileNamePrefix + "Caller.cs",
                        editedCallerSource)
                });
        }

        private static Task<HotReloadOrchestratorResult> RunWithOverridesAsync(
            string[] files,
            Dictionary<string, string> overrides)
        {
            return HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                files,
                contentPathOverride: null,
                CancellationToken.None,
                new Dictionary<string, string>(overrides));
        }

        // Counts the outcomes of the given kinds, only those of the named file when one is given.
        private static int CountOutcomesOfKindForFile(
            HotReloadOrchestratorResult result,
            string fileName,
            params HotReloadMethodOutcomeKind[] kinds)
        {
            int count = 0;
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                bool fileMatches = fileName == null || (outcome.FilePath != null && outcome.FilePath.EndsWith(fileName, StringComparison.Ordinal));
                if (fileMatches && Array.IndexOf(kinds, outcome.Kind) >= 0)
                {
                    count++;
                }
            }

            return count;
        }

        private static string InsertHostMember(string memberText)
        {
            string source = ReadFixture(HostFileName);
            Assert.That(source, Does.Contain(HostValueAnchor), "Precondition: host anchor must exist.");
            return source.Replace(HostValueAnchor, memberText + HostValueAnchor, StringComparison.Ordinal);
        }

        private static string InsertCallerMember(string memberText)
        {
            return ReplaceInSource(ReadFixture(CallerFileName), CallerMemberAnchor, memberText + CallerMemberAnchor);
        }

        // The host declares added method Added() while its existing Value() body no longer
        // compiles, so the whole host file is refused and Added() never exists at runtime.
        private static string BrokenHostDeclaringAdded()
        {
            string hostSource = InsertHostMember(
                "        public int Added()\n        {\n            return 41;\n        }\n\n");
            return ReplaceInSource(hostSource, "return 1;", "int broken = \"not an int\";\n            return broken;");
        }

        // Why exactly one row: an isolation that fell back to failing the whole group would add a
        // file-level or shim-compile Failed row while every per-method assertion still held.
        private static void AssertOnlyFailureIsBrokenHostValue(HotReloadOrchestratorResult result)
        {
            List<HotReloadMethodOutcome> failures = new List<HotReloadMethodOutcome>();
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                if (outcome.Kind == HotReloadMethodOutcomeKind.Failed)
                {
                    failures.Add(outcome);
                }
            }

            Assert.That(failures.Count, Is.EqualTo(1), FormatOutcomes(result));
            Assert.That(
                failures[0].Method,
                Does.Contain(nameof(HotReloadCrossFileAddedMemberHost) + ".Value("),
                FormatOutcomes(result));
            Assert.That(failures[0].FilePath, Is.EqualTo(FixturePath(HostFileName)));
        }

        private static void AssertIsolatedCallerSkip(
            HotReloadOrchestratorResult result,
            string methodNamePart,
            string calledMethodName,
            string expectedFilePath)
        {
            HotReloadMethodOutcome skip = FindOutcome(result, HotReloadMethodOutcomeKind.Skipped, methodNamePart);
            AssertNamesUnappliedCallee(skip.Reason, calledMethodName, FormatOutcomes(result));
            Assert.That(skip.FilePath, Is.EqualTo(expectedFilePath));
        }

        // The worker names the callee in its source spelling, so the test checks the method name
        // inside the quoted callee rather than spelling out every namespace and parameter type.
        private static void AssertNamesUnappliedCallee(string reason, string calledMethodName, string context)
        {
            string[] parts = HotReloadConstants.UnappliedAddedMethodCallerSkipReasonFormat.Split(new[] { "{0}" }, StringSplitOptions.None);
            Assert.That(reason, Does.StartWith(parts[0]), context);
            Assert.That(reason, Does.EndWith(parts[1]), context);
            string callee = reason.Substring(parts[0].Length, reason.Length - parts[0].Length - parts[1].Length);
            Assert.That(callee, Does.Contain("." + calledMethodName + "("), context);
        }

        private static string ReplaceHostBody(string bodyAnchor, string bodyText)
        {
            return ReplaceInSource(ReadFixture(HostFileName), bodyAnchor, bodyText);
        }

        private static string ReplaceCallerBody(string bodyAnchor, string bodyText)
        {
            return ReplaceInSource(ReadFixture(CallerFileName), bodyAnchor, bodyText);
        }

        private static string ReplaceInSource(string source, string anchor, string replacement)
        {
            Assert.That(source, Does.Contain(anchor), "Precondition: anchor must exist: " + anchor);
            return source.Replace(anchor, replacement, StringComparison.Ordinal);
        }

        private static string ReadFixture(string fileName)
        {
            return File.ReadAllText(FixturePath(fileName));
        }

        private static string FixturePath(string fileName)
        {
            string path = Path.GetFullPath(
                Path.Combine(Application.dataPath, "Tests", "Editor", "HotReload", fileName));
            Assert.That(File.Exists(path), Is.True, "Fixture missing: " + path);
            return path;
        }

        private static string CrossAssemblyFixturePath()
        {
            string path = Path.GetFullPath(
                Path.Combine(
                    Application.dataPath,
                    "Tests",
                    "Editor",
                    "HotReloadCallSiteCrossAssembly",
                    CrossAssemblyFileName));
            Assert.That(File.Exists(path), Is.True, "Fixture missing: " + path);
            return path;
        }

        private static string HostProjectRelativePath()
        {
            return "Assets/Tests/Editor/HotReload/" + HostFileName;
        }

        private static string CallerProjectRelativePath()
        {
            return "Assets/Tests/Editor/HotReload/" + CallerFileName;
        }

        private static void AssertNoFailure(HotReloadOrchestratorResult result)
        {
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                Assert.That(
                    outcome.Kind,
                    Is.Not.EqualTo(HotReloadMethodOutcomeKind.Failed),
                    "Unexpected failure.\n" + FormatOutcomes(result));
            }
        }

        private static void AssertNothingApplied(HotReloadOrchestratorResult result)
        {
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                Assert.That(
                    outcome.Kind,
                    Is.Not.EqualTo(HotReloadMethodOutcomeKind.Patched),
                    "Nothing may be applied here.\n" + FormatOutcomes(result));
                Assert.That(
                    outcome.Kind,
                    Is.Not.EqualTo(HotReloadMethodOutcomeKind.Added),
                    "Nothing may be applied here.\n" + FormatOutcomes(result));
            }
        }

        private static void AssertKind(
            HotReloadOrchestratorResult result,
            HotReloadMethodOutcomeKind kind,
            string methodNamePart)
        {
            FindOutcome(result, kind, methodNamePart);
        }

        private static HotReloadMethodOutcome FindOutcome(
            HotReloadOrchestratorResult result,
            HotReloadMethodOutcomeKind kind,
            string methodNamePart)
        {
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                if (outcome.Kind == kind && outcome.Method != null && outcome.Method.Contains(methodNamePart))
                {
                    return outcome;
                }
            }

            Assert.Fail("Expected " + kind + " for " + methodNamePart + ".\n" + FormatOutcomes(result));
            return null;
        }

        // The outcome of the method whose signature the edit replaced, whatever kind the gate
        // and the applier gave it.
        private static HotReloadMethodOutcome FindReplacementOutcome(
            HotReloadOrchestratorResult result,
            string methodNamePart)
        {
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                if (outcome.Method != null && outcome.Method.Contains(methodNamePart))
                {
                    return outcome;
                }
            }

            Assert.Fail("Expected an outcome for " + methodNamePart + ".\n" + FormatOutcomes(result));
            return null;
        }

        // Every outcome must report the fixture file whose type declares the method, so a group
        // run cannot attribute one file's rows to another.
        private static void AssertOutcomeFilePathsMatchDeclaringFile(HotReloadOrchestratorResult result)
        {
            string hostPath = FixturePath(HostFileName);
            string callerPath = FixturePath(CallerFileName);
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                string expected = outcome.Method != null
                    && outcome.Method.Contains(nameof(HotReloadCrossFileAddedMemberCaller))
                        ? callerPath
                        : hostPath;
                Assert.That(
                    outcome.FilePath,
                    Is.EqualTo(expected),
                    "Outcome names the wrong file: " + outcome.Method);
            }
        }

        private static int CountAddedFieldsLifetimeWarnings(HotReloadOrchestratorResult result)
        {
            string prefix = HotReloadConstants.AddedFieldsLifetimeWarningFormat.Substring(
                0,
                HotReloadConstants.AddedFieldsLifetimeWarningFormat.IndexOf("{0}", StringComparison.Ordinal));
            int count = 0;
            foreach (string warning in result.Warnings)
            {
                if (warning != null && warning.StartsWith(prefix, StringComparison.Ordinal))
                {
                    count++;
                }
            }

            return count;
        }

        private static string FormatOutcomes(HotReloadOrchestratorResult result)
        {
            List<string> lines = new List<string>();
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                lines.Add(outcome.Kind + " " + outcome.Method + " @" + outcome.FilePath + " :: " + outcome.Reason);
            }

            return string.Join("\n", lines);
        }

        private static void AssertHostAddedIsAppliedNotAlreadyActive(HotReloadOrchestratorResult result)
        {
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                if (outcome.Method == null || !outcome.Method.Contains("Added"))
                {
                    continue;
                }

                Assert.That(
                    outcome.Kind,
                    Is.Not.EqualTo(HotReloadMethodOutcomeKind.AlreadyActive),
                    "Host Added must not be AlreadyActive.\n" + FormatOutcomes(result));
                Assert.That(
                    outcome.Kind == HotReloadMethodOutcomeKind.Added
                    || outcome.Kind == HotReloadMethodOutcomeKind.Patched,
                    Is.True,
                    "Host Added must be Added or Patched.\n" + FormatOutcomes(result));
                return;
            }

            Assert.Fail("Expected an Added or Patched host Added row.\n" + FormatOutcomes(result));
        }

        private static HotReloadMethodOutcome FindOutcomeForFile(
            HotReloadOrchestratorResult result,
            string filePath,
            HotReloadMethodOutcomeKind kind,
            string methodNamePart)
        {
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                if (outcome.Kind == kind
                    && outcome.FilePath == filePath
                    && outcome.Method != null
                    && outcome.Method.Contains(methodNamePart))
                {
                    return outcome;
                }
            }

            Assert.Fail(
                "Expected " + kind + " for " + methodNamePart + " at " + filePath + ".\n"
                + FormatOutcomes(result));
            return null;
        }

        private static int CountOutcomesForFile(HotReloadOrchestratorResult result, string filePath)
        {
            return CollectOutcomesForFile(result, filePath).Count;
        }

        private static List<HotReloadMethodOutcome> CollectOutcomesForFile(
            HotReloadOrchestratorResult result,
            string filePath)
        {
            List<HotReloadMethodOutcome> matches = new List<HotReloadMethodOutcome>();
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                if (outcome.FilePath == filePath)
                {
                    matches.Add(outcome);
                }
            }

            return matches;
        }

        private static List<HotReloadMethodOutcome> CollectOutcomesForFileName(
            HotReloadOrchestratorResult result,
            string fileName)
        {
            List<HotReloadMethodOutcome> matches = new List<HotReloadMethodOutcome>();
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                if (outcome.FilePath != null
                    && outcome.FilePath.EndsWith(fileName, StringComparison.Ordinal))
                {
                    matches.Add(outcome);
                }
            }

            return matches;
        }

        private static void AssertWarningContains(
            HotReloadOrchestratorResult result,
            string pathPart,
            string textPart)
        {
            foreach (string warning in result.Warnings)
            {
                if (warning != null
                    && warning.Contains(pathPart)
                    && warning.Contains(textPart))
                {
                    return;
                }
            }

            Assert.Fail(
                "Expected a warning containing '" + pathPart + "' and '" + textPart + "'.\n"
                + string.Join("\n", result.Warnings));
        }

        private static int CountWarningsContaining(HotReloadOrchestratorResult result, string textPart)
        {
            int count = 0;
            foreach (string warning in result.Warnings)
            {
                if (warning != null && warning.Contains(textPart))
                {
                    count++;
                }
            }

            return count;
        }
    }
}
