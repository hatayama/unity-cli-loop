using System;
using System.Collections.Generic;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Covers where a file stands once a run has written its sibling records, which decides
    /// whether a later reload brings the file back.
    /// </summary>
    public class HotReloadRunSiblingLedgerUpdatesTests
    {
        private const string EnumPath = "Assets/Scripts/Kinds.cs";
        private const string OtherPath = "Assets/Scripts/World.cs";
        private const string CurrentHash = "hash-current";
        private const string OlderHash = "hash-older";

        /// <summary>
        /// What: a file the run was neither given nor brought back reads as not in the run.
        /// </summary>
        [Test]
        public void DescribeAfterApply_FileOutsideTheRun_IsNotInRun()
        {
            using (HotReloadDomain domain = HotReloadCompositionRoot.CreateProductionDomain())
            {
                HotReloadRunSiblingLedgerUpdates updates = new HotReloadRunSiblingLedgerUpdates(domain);
                updates.Observe(OtherPath, AppliedResult(OtherPath));
                updates.ApplyTo(domain);

                Assert.That(
                    updates.DescribeAfterApply(new HotReloadDomainCarriedInLookup(domain), EnumPath),
                    Is.EqualTo(HotReloadCarriedInState.NotInRun));
            }
        }

        /// <summary>
        /// What: a file the run applied a change from reads as applied in this run.
        /// </summary>
        [Test]
        public void DescribeAfterApply_FileWithAppliedChange_IsAppliedInThisRun()
        {
            using (HotReloadDomain domain = HotReloadCompositionRoot.CreateProductionDomain())
            {
                HotReloadRunSiblingLedgerUpdates updates = new HotReloadRunSiblingLedgerUpdates(domain);
                updates.Observe(EnumPath, AppliedResult(EnumPath));
                updates.ApplyTo(domain);

                Assert.That(
                    updates.DescribeAfterApply(new HotReloadDomainCarriedInLookup(domain), EnumPath),
                    Is.EqualTo(HotReloadCarriedInState.AppliedInThisRun));
            }
        }

        /// <summary>
        /// What: a companion whose source changed since it was recorded is dropped from the
        /// ledger, so the next reload does not warn about it again.
        /// </summary>
        [Test]
        public void ApplyTo_ChangedCompanion_IsRemovedFromTheLedger()
        {
            using (HotReloadDomain domain = HotReloadCompositionRoot.CreateProductionDomain())
            {
                domain.CompanionSources.Record(EnumPath, OlderHash);
                HotReloadRunSiblingLedgerUpdates updates = new HotReloadRunSiblingLedgerUpdates(domain);
                updates.NoteChangedCompanion(EnumPath, "Game");
                updates.ApplyTo(domain);

                Assert.That(domain.CompanionSources.TryGetHash(EnumPath), Is.Null);
            }
        }

        /// <summary>
        /// What: a changed companion stays in the ledger when the run refused its assembly. Nothing of that
        /// assembly is different then, so the reload after the repair has to notice the change again.
        /// </summary>
        [TestCase("Game", OlderHash)]
        [TestCase("Other", null)]
        public void ApplyTo_ChangedCompanionWhileAnAssemblyIsRefused_StaysOnlyWhenItIsOfThatAssembly(string assemblyName, string hash)
        {
            using (HotReloadDomain domain = HotReloadCompositionRoot.CreateProductionDomain())
            {
                domain.CompanionSources.Record(EnumPath, OlderHash);
                HotReloadRunSiblingLedgerUpdates updates = new HotReloadRunSiblingLedgerUpdates(domain);
                updates.NoteChangedCompanion(EnumPath, assemblyName);
                updates.Observe(OtherPath, RefusedAssemblyResult());
                updates.ApplyTo(domain);

                Assert.That(domain.CompanionSources.TryGetHash(EnumPath), Is.EqualTo(hash));
            }
        }

        /// <summary>
        /// What: a file left Skipped or Failed whose source went back to its compiled source loses
        /// its applied-source record, so later reloads stop taking it for a file to retry.
        /// </summary>
        [Test]
        public void ApplyTo_RevertedRetry_ClearsTheAppliedSourceRecord()
        {
            using (HotReloadDomain domain = HotReloadCompositionRoot.CreateProductionDomain())
            {
                domain.AppliedSources.RecordAppliedSource(EnumPath, CurrentHash, false, "/worker-copy/Recorded.cs", Array.Empty<HotReloadUnappliedRow>(), Array.Empty<string>());
                HotReloadRunSiblingLedgerUpdates updates = new HotReloadRunSiblingLedgerUpdates(domain);
                updates.NoteRevertedRetry(EnumPath);
                updates.ApplyTo(domain);

                Assert.That(domain.AppliedSources.TryGetAppliedSource(EnumPath), Is.Null);
            }
        }

        /// <summary>
        /// What: such a file loses its companion record too, because the edited source that record
        /// would bring back is gone.
        /// </summary>
        [Test]
        public void ApplyTo_RevertedRetry_ForgetsTheCompanionRecordToo()
        {
            using (HotReloadDomain domain = HotReloadCompositionRoot.CreateProductionDomain())
            {
                domain.AppliedSources.RecordAppliedSource(EnumPath, CurrentHash, false, "/worker-copy/Recorded.cs", Array.Empty<HotReloadUnappliedRow>(), Array.Empty<string>());
                domain.CompanionSources.Record(EnumPath, OlderHash);
                HotReloadRunSiblingLedgerUpdates updates = new HotReloadRunSiblingLedgerUpdates(domain);
                updates.NoteRevertedRetry(EnumPath);
                updates.ApplyTo(domain);

                Assert.That(domain.CompanionSources.TryGetHash(EnumPath), Is.Null);
            }
        }

        /// <summary>
        /// What: a file that applied nothing now but holds changes of an earlier reload reads as
        /// active from an earlier run.
        /// </summary>
        [Test]
        public void DescribeAfterApply_FileActiveBeforeTheRun_IsActiveFromEarlierRun()
        {
            using (HotReloadDomain domain = HotReloadCompositionRoot.CreateProductionDomain())
            {
                HotReloadRunSiblingLedgerUpdates updates = new HotReloadRunSiblingLedgerUpdates(domain);
                updates.Observe(EnumPath, UnchangedResult());
                updates.ApplyTo(domain);

                Assert.That(
                    updates.DescribeAfterApply(new StubLookup { ActivePath = EnumPath }, EnumPath),
                    Is.EqualTo(HotReloadCarriedInState.ActiveFromEarlierRun));
            }
        }

        /// <summary>
        /// What: a passed file with no row of its own is recorded as a companion when another
        /// file of the same run applied a change, so it reads as recorded at its current source.
        /// </summary>
        [Test]
        public void DescribeAfterApply_RowlessFileBesideAnAppliedFile_IsRecordedAtCurrentSource()
        {
            using (HotReloadDomain domain = HotReloadCompositionRoot.CreateProductionDomain())
            {
                HotReloadRunSiblingLedgerUpdates updates = new HotReloadRunSiblingLedgerUpdates(domain);
                updates.Observe(EnumPath, UnchangedResult());
                updates.Observe(OtherPath, AppliedResult(OtherPath));
                updates.ApplyTo(domain);

                Assert.That(
                    updates.DescribeAfterApply(new HotReloadDomainCarriedInLookup(domain), EnumPath),
                    Is.EqualTo(HotReloadCarriedInState.RecordedAtCurrentSource));
            }
        }

        /// <summary>
        /// What: a file of an assembly that was refused because of another file is recorded as a companion
        /// although the run applied nothing, and also when it came back for one more try after a skip: a
        /// reload of only the repaired file can need what it declares.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void ApplyTo_FileHeldBackByARefusal_IsRecordedAsCompanion(bool isRetried)
        {
            using (HotReloadDomain domain = HotReloadCompositionRoot.CreateProductionDomain())
            {
                HotReloadRunSiblingLedgerUpdates updates = new HotReloadRunSiblingLedgerUpdates(domain);
                if (isRetried)
                {
                    updates.NoteInclusion(EnumPath, HotReloadSiblingInclusionReason.RetryAfterSkip);
                }

                updates.Observe(EnumPath, RefusedAssemblyResult());
                updates.ApplyTo(domain);

                Assert.That(domain.CompanionSources.TryGetHash(EnumPath), Is.EqualTo(CurrentHash));
            }
        }

        /// <summary>
        /// What: a file of a refused assembly that has a refused method or type of its own is not recorded
        /// so, nor one that adds members to a compiled enum or one the run did not read.
        /// </summary>
        [Test]
        public void ApplyTo_FileOfARefusedAssemblyWithAReasonOfItsOwn_IsNotRecordedAsCompanion()
        {
            HotReloadFileProcessResult[] results =
            {
                RefusedAssemblyResult(row: HotReloadMethodOutcome.Failed("World.Step()", "CS1002", EnumPath)),
                RefusedAssemblyResult(type: HotReloadIntroducedTypeOutcome.Failed("Game.Boss", "Game", EnumPath, "CS0246")),
                RefusedAssemblyResult(enumMember: "Kinds.Third"),
                RefusedAssemblyResult(hash: null)
            };

            foreach (HotReloadFileProcessResult result in results)
            {
                using (HotReloadDomain domain = HotReloadCompositionRoot.CreateProductionDomain())
                {
                    HotReloadRunSiblingLedgerUpdates updates = new HotReloadRunSiblingLedgerUpdates(domain);
                    updates.Observe(EnumPath, result);
                    updates.ApplyTo(domain);

                    Assert.That(domain.CompanionSources.TryGetHash(EnumPath), Is.Null);
                }
            }
        }

        /// <summary>
        /// What: a passed file whose only edit adds members to a compiled enum is not recorded as a
        /// companion even beside an applied file, so it reads as not recorded.
        /// </summary>
        [Test]
        public void ApplyTo_FileWithOnlyAddedEnumMembersBesideAnAppliedChange_IsNotRecordedAsCompanion()
        {
            using (HotReloadDomain domain = HotReloadCompositionRoot.CreateProductionDomain())
            {
                HotReloadRunSiblingLedgerUpdates updates = new HotReloadRunSiblingLedgerUpdates(domain);
                updates.Observe(EnumPath, AddedEnumMemberResult());
                updates.Observe(OtherPath, AppliedResult(OtherPath));
                updates.ApplyTo(domain);

                Assert.That(domain.CompanionSources.TryGetHash(EnumPath), Is.Null);
                Assert.That(
                    updates.DescribeAfterApply(new HotReloadDomainCarriedInLookup(domain), EnumPath),
                    Is.EqualTo(HotReloadCarriedInState.NotRecorded));
            }
        }

        /// <summary>
        /// What: a file whose applied-source record holds its current hash reads as recorded at
        /// its current source even when it has rows of its own.
        /// </summary>
        [Test]
        public void DescribeAfterApply_AppliedSourceRecordAtCurrentHash_IsRecordedAtCurrentSource()
        {
            using (HotReloadDomain domain = HotReloadCompositionRoot.CreateProductionDomain())
            {
                domain.AppliedSources.RecordAppliedSource(EnumPath, CurrentHash, false, "/worker-copy/Recorded.cs", Array.Empty<HotReloadUnappliedRow>(), Array.Empty<string>());
                HotReloadRunSiblingLedgerUpdates updates = new HotReloadRunSiblingLedgerUpdates(domain);
                updates.Observe(EnumPath, SkippedResult(EnumPath));
                updates.ApplyTo(domain);

                Assert.That(
                    updates.DescribeAfterApply(new HotReloadDomainCarriedInLookup(domain), EnumPath),
                    Is.EqualTo(HotReloadCarriedInState.RecordedAtCurrentSource));
            }
        }

        /// <summary>
        /// What: a run that applied nothing records no companion, so a rowless passed file reads
        /// as not recorded.
        /// </summary>
        [Test]
        public void DescribeAfterApply_RunThatAppliedNothing_IsNotRecorded()
        {
            using (HotReloadDomain domain = HotReloadCompositionRoot.CreateProductionDomain())
            {
                HotReloadRunSiblingLedgerUpdates updates = new HotReloadRunSiblingLedgerUpdates(domain);
                updates.Observe(EnumPath, UnchangedResult());
                updates.Observe(OtherPath, SkippedResult(OtherPath));
                updates.ApplyTo(domain);

                Assert.That(
                    updates.DescribeAfterApply(new HotReloadDomainCarriedInLookup(domain), EnumPath),
                    Is.EqualTo(HotReloadCarriedInState.NotRecorded));
            }
        }

        /// <summary>
        /// What: a companion record of older bytes survives a run that applied nothing, and the
        /// file still reads as not recorded, because only a return to those bytes brings it back.
        /// </summary>
        [Test]
        public void DescribeAfterApply_CompanionRecordOfOlderBytes_IsNotRecorded()
        {
            using (HotReloadDomain domain = HotReloadCompositionRoot.CreateProductionDomain())
            {
                domain.CompanionSources.Record(EnumPath, OlderHash);
                HotReloadRunSiblingLedgerUpdates updates = new HotReloadRunSiblingLedgerUpdates(domain);
                updates.Observe(EnumPath, UnchangedResult());
                updates.Observe(OtherPath, SkippedResult(OtherPath));
                updates.ApplyTo(domain);

                Assert.That(domain.CompanionSources.TryGetHash(EnumPath), Is.EqualTo(OlderHash));
                Assert.That(
                    updates.DescribeAfterApply(new HotReloadDomainCarriedInLookup(domain), EnumPath),
                    Is.EqualTo(HotReloadCarriedInState.NotRecorded));
            }
        }

        /// <summary>
        /// What: reading the state before the run's records are written is refused.
        /// </summary>
        [Test]
        public void DescribeAfterApply_BeforeApplyTo_Throws()
        {
            using (HotReloadDomain domain = HotReloadCompositionRoot.CreateProductionDomain())
            {
                HotReloadRunSiblingLedgerUpdates updates = new HotReloadRunSiblingLedgerUpdates(domain);
                updates.Observe(EnumPath, UnchangedResult());

                Assert.Throws<InvalidOperationException>(
                    () => updates.DescribeAfterApply(new HotReloadDomainCarriedInLookup(domain), EnumPath));
            }
        }

        private static HotReloadFileProcessResult UnchangedResult()
        {
            return new HotReloadFileProcessResult(
                new List<HotReloadMethodOutcome>(),
                new List<string>(),
                0,
                sourceContentSha256: CurrentHash);
        }

        private static HotReloadFileProcessResult RefusedAssemblyResult(
            HotReloadMethodOutcome row = null,
            HotReloadIntroducedTypeOutcome type = null,
            string enumMember = null,
            string hash = CurrentHash)
        {
            List<HotReloadMethodOutcome> rows = new List<HotReloadMethodOutcome>();
            if (row != null)
            {
                rows.Add(row);
            }

            return new HotReloadFileProcessResult(
                rows,
                new List<string>(),
                0,
                sourceContentSha256: hash,
                introducedTypes: type == null ? null : new[] { type },
                addedEnumMemberNames: enumMember == null ? null : new[] { enumMember },
                refusedAssemblyName: "Game");
        }

        private static HotReloadFileProcessResult AddedEnumMemberResult()
        {
            return new HotReloadFileProcessResult(
                new List<HotReloadMethodOutcome>(),
                new List<string>(),
                0,
                sourceContentSha256: CurrentHash,
                addedEnumMemberNames: new[] { "Kinds.Third" });
        }

        private static HotReloadFileProcessResult AppliedResult(string path)
        {
            return new HotReloadFileProcessResult(
                new List<HotReloadMethodOutcome> { HotReloadMethodOutcome.Patched("World.Tick()", path) },
                new List<string>(),
                1,
                sourceContentSha256: "hash-applied");
        }

        private static HotReloadFileProcessResult SkippedResult(string path)
        {
            return new HotReloadFileProcessResult(
                new List<HotReloadMethodOutcome> { HotReloadMethodOutcome.Skipped("World.Step()", "skipped", path) },
                new List<string>(),
                0,
                sourceContentSha256: CurrentHash);
        }

        private sealed class StubLookup : IHotReloadCarriedInLookup
        {
            public string ActivePath { get; set; }

            public string TryGetCompanionHash(string projectRelativePath)
            {
                return null;
            }

            public string TryGetAppliedHash(string projectRelativePath)
            {
                return null;
            }

            public bool IsActive(string projectRelativePath)
            {
                return string.Equals(projectRelativePath, ActivePath, StringComparison.Ordinal);
            }
        }
    }
}
