using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

using HarmonyLib;
using NUnit.Framework;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.Infrastructure;
using io.github.hatayama.UnityCliLoop.Runtime;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// EditMode coverage for the hot-reload / source pause-point contract:
    /// shim-path enable after apply, restore arming after RevertAll, and suppress flags.
    /// </summary>
    public class HotReloadPausePointContractTests
    {
        private const string FixtureProjectRelativePath =
            "Assets/Tests/Editor/HotReload/HotReloadE2EFixtures.cs";

        private HotReloadDomainTestScope _scope;

        [SetUp]
        public void SetUp()
        {
            _scope = new HotReloadDomainTestScope();
            UloopPausePointRegistry.ConfigureForTests(new FakePausePointPauseController(), () => DateTime.UtcNow);
        }

        [TearDown]
        public void TearDown()
        {
            _scope.Dispose();
            SourcePausePointPatcher.UnpatchAll();
            UloopPausePointRegistry.ResetForTests();
        }

        /// <summary>
        /// What: after hot-reload of SummarizeCells, pause on return captures both the
        /// interface-typed local (cells) and total — Release shim opts must not drop cells.
        /// </summary>
        [Test]
        public async Task Enable_OnHotReloadedInterfaceLocal_CapturesCellsAndTotal()
        {
            string editedSource = BuildEditedSummarizeCellsWithBoostedTotal();
            int enableLine = FindLineNumber(editedSource, "return total;");
            Assert.That(enableLine, Is.GreaterThan(0));

            await HotReloadFromEditedSourceAsync(editedSource, "ContractInterfaceLocalCells.cs");

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enable.Success, Is.True, enable.Message + " / " + enable.RecommendedNextAction);
            Assert.That(enable.RetargetedToHotReloadPatch, Is.True);
            Assert.That(enable.ResolvedLine, Is.GreaterThan(0));

            HotReloadE2EFixture fixture = new HotReloadE2EFixture();
            int result = fixture.SummarizeCells();
            Assert.That(result, Is.EqualTo(4));

            UloopPausePointSnapshot status = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(status.IsHit, Is.True);
            Assert.That(
                status.CapturedVariables.Any(v => v.Name == "cells"),
                Is.True,
                "Expected interface local 'cells' in CapturedVariables: " + FormatCaptured(status));
            Assert.That(
                status.CapturedVariables.Any(v => v.Name == "total"),
                Is.True,
                "Expected local 'total' in CapturedVariables: " + FormatCaptured(status));
        }

        /// <summary>
        /// What: after a transplant hot-reload, enable-pause-point on an edited-body line hits
        /// and captures an added local (LocalBuilder hand-off) with the edited return value.
        /// </summary>
        [Test]
        public async Task Enable_OnHotReloadedTransplantBody_HitsAndCapturesAddedLocal()
        {
            string editedSource = BuildEditedComputeWithBoostedLocal();
            // Why return line (not the declaration): sequence points on the declaration can land
            // before the local enters the PDB scope, so capture would omit `boosted`.
            int enableLine = FindLineNumber(editedSource, "return boosted;");
            Assert.That(enableLine, Is.GreaterThan(0));

            await HotReloadFromEditedSourceAsync(editedSource, "ContractTransplantBoosted.cs");

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enable.Success, Is.True, enable.Message + " / " + enable.RecommendedNextAction);
            Assert.That(enable.RetargetedToHotReloadPatch, Is.True);
            Assert.That(enable.ResolvedLine, Is.GreaterThan(0));

            HotReloadE2EFixture fixture = new HotReloadE2EFixture();
            int result = fixture.ComputeWithPrivate(5);
            Assert.That(result, Is.EqualTo(fixture.SecretForAssert + 5 + 100));

            UloopPausePointSnapshot status = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(status.IsHit, Is.True);
            UloopCapturedVariable boosted = status.CapturedVariables.FirstOrDefault(v => v.Name == "boosted");
            Assert.That(boosted, Is.Not.Null, FormatCaptured(status));
            Assert.That(boosted.Value, Is.EqualTo(result.ToString()));
        }

        /// <summary>
        /// What: after a transplant hot-reload, pausing on the return that uses a string assigned
        /// in the immediately preceding straight-line statement captures that local's real value.
        /// Why this shape: the transplant preamble is two instructions; an earlier assignment
        /// (including the loop in Enable_OnHotReloadedTransplantBody_HitsAndCapturesAddedLocal)
        /// still shows the final value when capture runs two instructions early.
        /// </summary>
        [Test]
        public async Task Enable_OnHotReloadedTransplantBody_CapturesStringAssignedOnPreviousLine()
        {
            string editedSource = BuildEditedComputeWithPrecedingStringLocal();
            int enableLine = FindLineNumber(editedSource, "return tagged.Length;");
            Assert.That(enableLine, Is.GreaterThan(0));

            await HotReloadFromEditedSourceAsync(editedSource, "ContractTransplantPrecedingString.cs");

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enable.Success, Is.True, enable.Message + " / " + enable.RecommendedNextAction);
            Assert.That(enable.RetargetedToHotReloadPatch, Is.True);
            Assert.That(enable.ResolvedLine, Is.GreaterThan(0));

            HotReloadE2EFixture fixture = new HotReloadE2EFixture();
            int result = fixture.ComputeWithPrivate(5);
            Assert.That(result, Is.EqualTo("patched-tag".Length));

            UloopPausePointSnapshot status = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(status.IsHit, Is.True);
            UloopCapturedVariable tagged = status.CapturedVariables.FirstOrDefault(v => v.Name == "tagged");
            Assert.That(tagged, Is.Not.Null, FormatCaptured(status));
            Assert.That(tagged.Value, Is.EqualTo("patched-tag"));
        }

        /// <summary>
        /// What: after a delegation hot-reload, enable on the shim body hits with synthetic
        /// "this" and never exposes __uloopInstance as a captured parameter name. The target body
        /// raises an event, which needs event accessors and so stays a whole-body delegation.
        /// </summary>
        [Test]
        public async Task Enable_OnHotReloadedDelegationBody_HitsWithoutUloopInstanceParameter()
        {
            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            const string compiledBody =
                "public void RaisePing(int value)\n        {\n"
                + "            Pinged?.Invoke(value);\n"
                + "        }";
            Assert.That(onDisk, Does.Contain(compiledBody), "Precondition: RaisePing body must exist.");
            string editedSource = onDisk.Replace(
                compiledBody,
                "public void RaisePing(int value)\n        {\n"
                + "            int tagged = value + 7;\n"
                + "            Pinged?.Invoke(tagged);\n"
                + "        }",
                StringComparison.Ordinal);
            int enableLine = FindLineNumber(editedSource, "int tagged = value + 7;");
            Assert.That(enableLine, Is.GreaterThan(0));

            await HotReloadFromEditedSourceAsync(editedSource, "ContractDelegationRaise.cs");
            HotReloadShimMethodLookup raiseEntry = FindShimLookupEntry(nameof(HotReloadE2EFixture.RaisePing));
            Assert.That(raiseEntry.IsDelegation, Is.True);

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enable.Success, Is.True, enable.Message + " / " + enable.RecommendedNextAction);
            Assert.That(enable.RetargetedToHotReloadPatch, Is.True);
            Assert.That(enable.ResolvedLine, Is.GreaterThan(0));

            HotReloadE2EFixture fixture = new HotReloadE2EFixture();
            int received = 0;
            fixture.Pinged += v => received = v;
            fixture.RaisePing(5);
            Assert.That(received, Is.EqualTo(5 + 7));

            UloopPausePointSnapshot status = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(status.IsHit, Is.True);
            Assert.That(
                status.CapturedVariables.Any(v => v.Name == "__uloopInstance"),
                Is.False,
                FormatCaptured(status));
            Assert.That(
                status.CapturedVariables.Any(v => v.Name == "this"),
                Is.True,
                FormatCaptured(status));
        }

        /// <summary>
        /// What: a body whose lambda alone reaches a private member is hot-reloaded as a
        /// transplant, and enable on it hits with synthetic "this" and no __uloopInstance.
        /// </summary>
        [Test]
        public async Task Enable_OnHotReloadedClosureScopedTransplantBody_HitsWithoutUloopInstanceParameter()
        {
            string editedSource = BuildEditedLambdaPrivate();
            int enableLine = FindLineNumber(editedSource, "return pred(threshold) ? 7 : 0;");
            Assert.That(enableLine, Is.GreaterThan(0));

            await HotReloadFromEditedSourceAsync(editedSource, "ContractTransplantLambda.cs");
            HotReloadShimMethodLookup lambdaEntry = FindShimLookupEntry(nameof(HotReloadE2EFixture.LambdaPrivate));
            Assert.That(lambdaEntry.IsDelegation, Is.False);

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enable.Success, Is.True, enable.Message + " / " + enable.RecommendedNextAction);
            Assert.That(enable.RetargetedToHotReloadPatch, Is.True);
            Assert.That(enable.ResolvedLine, Is.GreaterThan(0));

            HotReloadE2EFixture fixture = new HotReloadE2EFixture();
            Assert.That(fixture.LambdaPrivate(5), Is.EqualTo(7));

            UloopPausePointSnapshot status = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(status.IsHit, Is.True);
            Assert.That(
                status.CapturedVariables.Any(v => v.Name == "__uloopInstance"),
                Is.False,
                FormatCaptured(status));
            Assert.That(
                status.CapturedVariables.Any(v => v.Name == "this"),
                Is.True,
                FormatCaptured(status));
        }

        private static HotReloadShimMethodLookup FindShimLookupEntry(string methodName)
        {
            HotReloadShimFileLookup lookup =
                HotReloadPausePointCoordination.HotReloadSide?.GetShimLookupForFile(FixtureProjectRelativePath);
            Assert.That(lookup, Is.Not.Null);
            HotReloadShimMethodLookup entry = lookup.Methods.FirstOrDefault(
                m => m.OriginalMethod != null && m.OriginalMethod.Name == methodName);
            Assert.That(entry, Is.Not.Null, "No shim lookup entry for " + methodName);
            return entry;
        }

        /// <summary>
        /// What: arm → transplant hot-reload auto-retargets (not suppress) and hits the edited body.
        /// </summary>
        [Test]
        public async Task ArmThenHotReload_AutoRetargetsAndHitsEditedBody()
        {
            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            int enableLine = FindLineNumber(onDisk, "return _secret + delta;");
            Assert.That(enableLine, Is.GreaterThan(0));

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enable.Success, Is.True, enable.Message);

            string editedSource = BuildEditedComputePlusHundred(onDisk);
            await HotReloadFromEditedSourceAsync(editedSource, "ContractArmThenPatch.cs");

            UloopPausePointSnapshot afterPatch = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(afterPatch.SuppressedByHotReload, Is.False);
            Assert.That(afterPatch.RetargetedToHotReloadPatch, Is.True);

            HotReloadE2EFixture fixture = new HotReloadE2EFixture();
            int result = fixture.ComputeWithPrivate(5);
            Assert.That(result, Is.EqualTo(fixture.SecretForAssert + 5 + 100));
            Assert.That(UloopPausePointRegistry.GetStatus(enable.Id).IsHit, Is.True);
        }

        /// <summary>
        /// What: retarget rewrites registry ResolvedLine/Text (not just enable-time values) and
        /// apply Warnings include the post-retarget detail; a sentinel previous text records
        /// line-drift through PendingRetargetLineDriftWarnings.
        /// </summary>
        [Test]
        public async Task ArmThenHotReload_RetargetRewritesResolvedLineAndRecordsDrift()
        {
            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            int enableLine = FindLineNumber(onDisk, "return _secret + delta;");
            Assert.That(enableLine, Is.GreaterThan(0));

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enable.Success, Is.True, enable.Message);
            Assert.That(enable.ResolvedLine, Is.GreaterThan(0));
            int enableResolvedLine = enable.ResolvedLine;
            string enableResolvedText = enable.ResolvedLineText;
            Assert.That(enableResolvedText, Does.Contain("return _secret + delta;"));

            // Why clear then sentinel: prove retarget wrote the registry (enable alone cannot
            // satisfy post-patch assertions), and force a drift record against on-disk text.
            const string sentinelOldText = "SENTINEL_PRE_RETARGET_LINE_TEXT";
            UloopPausePointRegistry.SetResolvedLine(enable.Id, 0, null);
            Assert.That(UloopPausePointRegistry.GetStatus(enable.Id).ResolvedLine, Is.EqualTo(0));
            UloopPausePointRegistry.SetResolvedLine(enable.Id, enableResolvedLine, sentinelOldText);

            string editedSource = BuildEditedComputePlusHundred(onDisk);
            HotReloadResponse applyResponse =
                await HotReloadApplyFromEditedSourceAsync(editedSource, "ContractArmThenPatchResolved.cs");

            UloopPausePointSnapshot afterPatch = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(afterPatch.RetargetedToHotReloadPatch, Is.True);
            Assert.That(afterPatch.ResolvedLine, Is.GreaterThan(0));
            Assert.That(afterPatch.ResolvedLineText, Is.Not.EqualTo(sentinelOldText));
            Assert.That(afterPatch.ResolvedLineText, Does.Contain("return _secret + delta;"));

            string warningsJoined = string.Join(" | ", applyResponse.Warnings);
            Assert.That(
                warningsJoined,
                Does.Contain(
                    "Armed pause points were re-targeted onto the hot-reload patched bodies:"));
            Assert.That(
                warningsJoined,
                Does.Contain(
                    enable.Id + " (now line " + afterPatch.ResolvedLine + ": "
                    + afterPatch.ResolvedLineText + ")"));
            Assert.That(warningsJoined, Does.Contain("now targets a different statement"));
            Assert.That(warningsJoined, Does.Contain(sentinelOldText));
            Assert.That(warningsJoined, Does.Contain(afterPatch.ResolvedLineText));

            PausePointResponse statusResponse = PausePointResponse.FromSnapshot(afterPatch);
            Assert.That(statusResponse.ResolvedLine, Is.EqualTo(afterPatch.ResolvedLine));
            Assert.That(statusResponse.ResolvedLineText, Is.EqualTo(afterPatch.ResolvedLineText));

            PausePointStatusResponse bridgeStatus =
                PausePointStatusResponse.FromSnapshot(afterPatch);
            Assert.That(bridgeStatus.ResolvedLine, Is.EqualTo(afterPatch.ResolvedLine));
            Assert.That(bridgeStatus.ResolvedLineText, Is.EqualTo(afterPatch.ResolvedLineText));
        }

        /// <summary>
        /// What: an expired armed marker is reported once on the next hot-reload of its owner
        /// and does not re-warn on a later identical apply (AlreadyActive no-op; pending-drain
        /// already detached the expire event).
        /// </summary>
        [Test]
        public async Task HotReload_AfterExpire_WarnsOnceAndDoesNotRepeat()
        {
            DateTime nowUtc = new DateTime(2026, 8, 12, 12, 0, 0, DateTimeKind.Utc);
            UloopPausePointRegistry.ConfigureForTests(new FakePausePointPauseController(), () => nowUtc);

            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            int enableLine = FindLineNumber(onDisk, "return _secret + delta;");
            Assert.That(enableLine, Is.GreaterThan(0));

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 1,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enable.Success, Is.True, enable.Message);

            nowUtc = nowUtc.AddSeconds(2);
            UloopPausePointSnapshot expired = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(expired.Expired, Is.True);
            Assert.That(expired.Status, Is.EqualTo(UloopPausePointStatus.Expired));

            string editedSource = BuildEditedComputePlusHundred(onDisk);
            HotReloadResponse firstApply =
                await HotReloadApplyFromEditedSourceAsync(editedSource, "ContractExpiredWarn1.cs");
            string firstWarnings = string.Join(" | ", firstApply.Warnings);
            Assert.That(
                firstWarnings,
                Does.Contain(
                    "Expired pause points were not re-targeted and will not fire: " + enable.Id),
                firstWarnings);

            HotReloadResponse secondApply =
                await HotReloadApplyFromEditedSourceAsync(editedSource, "ContractExpiredWarn2.cs");
            string secondWarnings = string.Join(" | ", secondApply.Warnings);
            Assert.That(
                secondWarnings,
                Does.Not.Contain("Expired pause points were not re-targeted"),
                secondWarnings);
        }

        /// <summary>
        /// What: a SingleShot marker that hit and then expired when its capture window ended is
        /// not reported as an expired marker that was never re-targeted, since it already fired.
        /// </summary>
        [Test]
        public async Task HotReload_AfterSingleShotHitThenExpire_DoesNotWarnItWasNotRetargeted()
        {
            DateTime nowUtc = new DateTime(2026, 8, 12, 12, 0, 0, DateTimeKind.Utc);
            FakePausePointPauseController pauseController = new FakePausePointPauseController();
            UloopPausePointRegistry.ConfigureForTests(pauseController, () => nowUtc);

            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            int enableLine = FindLineNumber(onDisk, "return _secret + delta;");
            Assert.That(enableLine, Is.GreaterThan(0));

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 1,
                Mode = UloopPausePointCaptureMode.SingleShot
            });
            Assert.That(enable.Success, Is.True, enable.Message);

            HotReloadE2EFixture fixture = new HotReloadE2EFixture();
            fixture.ComputeWithPrivate(5);
            Assert.That(UloopPausePointRegistry.GetStatus(enable.Id).IsHit, Is.True);
            // The hit paused the Editor, and the countdown stays frozen until it resumes.
            pauseController.Resume();
            UloopPausePointRegistry.ClosePauseWindowIfEditorResumedExternally();

            nowUtc = nowUtc.AddSeconds(2);
            UloopPausePointSnapshot expired = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(expired.Status, Is.EqualTo(UloopPausePointStatus.Expired));
            Assert.That(expired.HitCount, Is.GreaterThan(0));

            HotReloadResponse apply = await HotReloadApplyFromEditedSourceAsync(
                BuildEditedComputePlusHundred(onDisk),
                "ContractHitThenExpired.cs");
            string warnings = string.Join(" | ", apply.Warnings);
            Assert.That(warnings, Does.Not.Contain("Expired pause points were not re-targeted"), warnings);
            // Leaving the marker out of the warning must not keep it in the owner ledger, or every
            // later reload of the method would evaluate it again.
            Assert.That(SourcePausePointPatcher.LogicalOwnerById.ContainsKey(enable.Id), Is.False);
            Assert.That(SourcePausePointPatcher.RequestById.ContainsKey(enable.Id), Is.False);
        }

        /// <summary>
        /// What: a Continuous marker that hit and later expired is still reported, because unlike a
        /// one-shot it would have kept firing on the edited body had it not expired.
        /// </summary>
        [Test]
        public async Task HotReload_AfterContinuousHitThenExpire_WarnsItWasNotRetargeted()
        {
            DateTime nowUtc = new DateTime(2026, 8, 12, 12, 0, 0, DateTimeKind.Utc);
            FakePausePointPauseController pauseController = new FakePausePointPauseController();
            UloopPausePointRegistry.ConfigureForTests(pauseController, () => nowUtc);

            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            int enableLine = FindLineNumber(onDisk, "return _secret + delta;");
            Assert.That(enableLine, Is.GreaterThan(0));

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 1,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enable.Success, Is.True, enable.Message);

            HotReloadE2EFixture fixture = new HotReloadE2EFixture();
            fixture.ComputeWithPrivate(5);
            pauseController.Resume();
            UloopPausePointRegistry.ClosePauseWindowIfEditorResumedExternally();

            nowUtc = nowUtc.AddSeconds(2);
            UloopPausePointSnapshot expired = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(expired.Status, Is.EqualTo(UloopPausePointStatus.Expired));
            Assert.That(expired.HitCount, Is.GreaterThan(0));

            HotReloadResponse apply = await HotReloadApplyFromEditedSourceAsync(
                BuildEditedComputePlusHundred(onDisk),
                "ContractContinuousHitThenExpired.cs");
            string warnings = string.Join(" | ", apply.Warnings);
            Assert.That(
                warnings,
                Does.Contain("Expired pause points were not re-targeted and will not fire: " + enable.Id),
                warnings);
        }

        /// <summary>
        /// What: restore-after-revert rewrites ResolvedLine when re-resolve succeeds, proving
        /// the restore SetResolvedLine path (not only enable/retarget) updates the registry.
        /// </summary>
        [Test]
        public async Task RevertAll_AfterRetarget_RestoresResolvedLineOnOriginalBody()
        {
            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            int enableLine = FindLineNumber(onDisk, "return _secret + delta;");
            Assert.That(enableLine, Is.GreaterThan(0));

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enable.Success, Is.True, enable.Message);

            UloopPausePointRegistry.SetResolvedLine(enable.Id, 0, null);
            await HotReloadFromEditedSourceAsync(
                BuildEditedComputePlusHundred(onDisk),
                "ContractRestoreResolvedLine.cs");
            Assert.That(UloopPausePointRegistry.GetStatus(enable.Id).ResolvedLine, Is.GreaterThan(0));
            Assert.That(UloopPausePointRegistry.GetStatus(enable.Id).RetargetedToHotReloadPatch, Is.True);

            UloopPausePointRegistry.SetResolvedLine(enable.Id, 0, null);
            HotReloadCompositionRoot.Services.Patcher.RevertAll();

            UloopPausePointSnapshot afterRevert = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(afterRevert.RetargetedToHotReloadPatch, Is.False);
            Assert.That(afterRevert.SuppressedByHotReload, Is.False);
            Assert.That(afterRevert.ResolvedLine, Is.GreaterThan(0));
            Assert.That(afterRevert.ResolvedLineText, Does.Contain("return _secret + delta;"));
        }

        /// <summary>
        /// What: a SingleShot marker that already hit (disarmed) is not retargeted or suppressed
        /// by a later hot-reload of the same method.
        /// </summary>
        [Test]
        public async Task HotReload_AfterSingleShotHit_DoesNotTouchDisarmedMarker()
        {
            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            int enableLine = FindLineNumber(onDisk, "return _secret + delta;");
            Assert.That(enableLine, Is.GreaterThan(0));

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.SingleShot
            });
            Assert.That(enable.Success, Is.True, enable.Message);

            HotReloadE2EFixture fixture = new HotReloadE2EFixture();
            Assert.That(fixture.ComputeWithPrivate(5), Is.EqualTo(fixture.SecretForAssert + 5));
            UloopPausePointSnapshot afterHit = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(afterHit.IsHit, Is.True);
            Assert.That(afterHit.IsEnabled, Is.False);

            await HotReloadFromEditedSourceAsync(
                BuildEditedComputePlusHundred(onDisk),
                "ContractSingleShotDisarmed.cs");

            UloopPausePointSnapshot afterPatch = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(afterPatch.RetargetedToHotReloadPatch, Is.False);
            Assert.That(afterPatch.SuppressedByHotReload, Is.False);
        }

        /// <summary>
        /// What: RevertAll after enable on a shim-only line cannot restore instrumentation and
        /// records RestoreAfterHotReloadRevertFailedReason exactly.
        /// </summary>
        [Test]
        public async Task RevertAll_AfterEnableOnShimOnlyLine_SuppressesWithRestoreReason()
        {
            string boostedEdit = BuildEditedComputeWithBoostedLocal();
            int enableLine = FindLineNumber(boostedEdit, "return boosted;");
            Assert.That(enableLine, Is.GreaterThan(0));
            await HotReloadFromEditedSourceAsync(boostedEdit, "ContractRestoreFailGen1.cs");

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enable.Success, Is.True, enable.Message);
            Assert.That(enable.RetargetedToHotReloadPatch, Is.True);

            HotReloadCompositionRoot.Services.Patcher.RevertAll();

            UloopPausePointSnapshot status = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(status.SuppressedByHotReload, Is.True);
            Assert.That(status.RetargetedToHotReloadPatch, Is.False);
            Assert.That(
                status.SuppressedByHotReloadReason,
                Is.EqualTo(SourcePausePointConstants.RestoreAfterHotReloadRevertFailedReason));
        }

        /// <summary>
        /// What: after enable on a patched body, a second hot-reload generation keeps the marker
        /// firing with the newer edited behavior (generation follow).
        /// </summary>
        [Test]
        public async Task ReApply_AfterEnable_FollowsNewGenerationAndHits()
        {
            string firstEdit = BuildEditedLambdaPrivate();
            int enableLine = FindLineNumber(firstEdit, "return pred(threshold) ? 7 : 0;");
            Assert.That(enableLine, Is.GreaterThan(0));
            await HotReloadFromEditedSourceAsync(firstEdit, "ContractDelegationFollowGen1.cs");

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enable.Success, Is.True, enable.Message);
            Assert.That(enable.RetargetedToHotReloadPatch, Is.True);

            string secondEdit = firstEdit.Replace(
                "return pred(threshold) ? 7 : 0;",
                "return pred(threshold) ? 8 : 0;",
                StringComparison.Ordinal);
            await HotReloadFromEditedSourceAsync(secondEdit, "ContractDelegationFollowGen2.cs");

            UloopPausePointSnapshot afterSecond = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(afterSecond.SuppressedByHotReload, Is.False);
            Assert.That(afterSecond.RetargetedToHotReloadPatch, Is.True);

            HotReloadE2EFixture fixture = new HotReloadE2EFixture();
            Assert.That(fixture.LambdaPrivate(0), Is.EqualTo(8));
            Assert.That(UloopPausePointRegistry.GetStatus(enable.Id).IsHit, Is.True);
        }

        /// <summary>
        /// What: shrinking the patched method so the armed line falls outside the shim range
        /// suppresses with a non-empty reason mirrored on status Warning.
        /// </summary>
        [Test]
        public async Task HotReload_ArmedLineOutsidePatchedMethod_SuppressesWithReason()
        {
            string boostedEdit = BuildEditedComputeWithBoostedLocal();
            int enableLine = FindLineNumber(boostedEdit, "return boosted;");
            Assert.That(enableLine, Is.GreaterThan(0));
            await HotReloadFromEditedSourceAsync(boostedEdit, "ContractRetargetFailGen1.cs");

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enable.Success, Is.True, enable.Message);

            // Why shrink: enableLine sits deep in the boosted body; the short +100 body ends
            // earlier, so shim resolve reports NotInPatchedMethod and retarget suppresses.
            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            string shortEdit = BuildEditedComputePlusHundred(onDisk);
            Assert.That(
                FindLineNumber(shortEdit, "return _secret + delta + 100;"),
                Is.LessThan(enableLine));
            await HotReloadFromEditedSourceAsync(shortEdit, "ContractRetargetFailGen2.cs");

            UloopPausePointSnapshot status = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(status.SuppressedByHotReload, Is.True);
            Assert.That(status.SuppressedByHotReloadReason, Is.Not.Null.And.Not.Empty);
            Assert.That(status.RetargetedToHotReloadPatch, Is.False);
            // Warning mirroring of the reason is covered by PausePointStatusResponseContractTests.
        }

        /// <summary>
        /// What: enabling on an async hot-reloaded body (struct MoveNext ShimDirect) hits with
        /// the edited await result.
        /// </summary>
        [Test]
        public async Task Enable_OnHotReloadedAsyncBody_HitsEditedResult()
        {
            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            string editedSource = onDisk.Replace(
                "public async Task<int> AsyncPrivateFieldAndMethod(int delta)\n        {\n"
                + "            await Task.Yield();\n"
                + "            return _secret + delta;\n"
                + "        }",
                "public async Task<int> AsyncPrivateFieldAndMethod(int delta)\n        {\n"
                + "            await Task.Yield();\n"
                + "            return _secret + delta + 100;\n"
                + "        }",
                StringComparison.Ordinal);
            Assert.That(editedSource, Is.Not.EqualTo(onDisk));
            int enableLine = FindLineNumber(editedSource, "return _secret + delta + 100;");
            Assert.That(enableLine, Is.GreaterThan(0));

            await HotReloadFromEditedSourceAsync(editedSource, "ContractAsyncMoveNext.cs");

            HotReloadShimFileLookup lookup =
                HotReloadPausePointCoordination.HotReloadSide?.GetShimLookupForFile(FixtureProjectRelativePath);
            Assert.That(lookup, Is.Not.Null);
            SourcePausePointShimResolution shimResolution =
                SourcePausePointShimResolver.Resolve(lookup, FixtureProjectRelativePath, enableLine);
            Assert.That(
                shimResolution.Kind,
                Is.EqualTo(SourcePausePointShimResolveKind.ShimDirect),
                shimResolution.ErrorMessage);

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enable.Success, Is.True, enable.Message + " / " + enable.RecommendedNextAction);
            // Without the retarget the compiled state machine would pass the capture checks below.
            Assert.That(enable.RetargetedToHotReloadPatch, Is.True);
            Assert.That(enable.ResolvedLine, Is.GreaterThan(0));

            HotReloadE2EFixture fixture = new HotReloadE2EFixture();
            int result = await fixture.AsyncPrivateFieldAndMethod(5);
            Assert.That(result, Is.EqualTo(fixture.SecretForAssert + 5 + 100));
            UloopPausePointSnapshot status = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(status.IsHit, Is.True);
            // The shim's state machine hoists the receiver parameter; it must surface as "this".
            Assert.That(
                status.CapturedVariables.Any(v => v.Name == HotReloadShimMethodLookup.ShimReceiverParameterName),
                Is.False,
                FormatCaptured(status));
            Assert.That(
                status.CapturedVariables.Any(v => v.Name == "this"),
                Is.True,
                FormatCaptured(status));
        }

        /// <summary>
        /// What: a pause point inside a local function of a hot-reloaded method captures the
        /// instance as "this" with its fields, although the shim compiles that local function
        /// to a static method that receives the instance inside a by-ref closure struct.
        /// </summary>
        [Test]
        public async Task Enable_OnHotReloadedLocalFunctionBody_CapturesInstanceAsThis()
        {
            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            const string compiledBody =
                "public int ComputeWithPrivate(int delta)\n        {\n"
                + "            return _secret + delta;\n"
                + "        }";
            Assert.That(onDisk, Does.Contain(compiledBody), "Precondition: ComputeWithPrivate body must exist.");
            string editedSource = onDisk.Replace(
                compiledBody,
                "public int ComputeWithPrivate(int delta)\n        {\n"
                + "            int Local()\n            {\n"
                + "                int localSum = _secret + delta + 200;\n"
                + "                return localSum;\n"
                + "            }\n\n"
                + "            return Local();\n"
                + "        }",
                StringComparison.Ordinal);
            int enableLine = FindLineNumber(editedSource, "return localSum;");
            Assert.That(enableLine, Is.GreaterThan(0));

            await HotReloadFromEditedSourceAsync(editedSource, "ContractLocalFunction.cs");

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enable.Success, Is.True, enable.Message + " / " + enable.RecommendedNextAction);
            Assert.That(enable.RetargetedToHotReloadPatch, Is.True);
            Assert.That(enable.ResolvedLine, Is.GreaterThan(0));

            HotReloadE2EFixture fixture = new HotReloadE2EFixture();
            Assert.That(fixture.ComputeWithPrivate(5), Is.EqualTo(fixture.SecretForAssert + 5 + 200));

            UloopPausePointSnapshot status = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(status.IsHit, Is.True);
            Assert.That(
                status.CapturedVariables.Any(v => v.Name == "this"),
                Is.True,
                FormatCaptured(status));
            Assert.That(
                status.CapturedVariables.Any(v => v.Name == HotReloadShimMethodLookup.ShimReceiverParameterName),
                Is.False,
                FormatCaptured(status));
        }

        /// <summary>
        /// What: a pause point inside a local function of a hot-reloaded method, where a lambda
        /// capturing the loop variable turns the loop scope into a closure class, captures the
        /// instance as "this" with its fields and the variables of every enclosing scope, although
        /// the instance and the method parameter travel in a by-ref closure struct that the loop
        /// closure class does not link to.
        /// </summary>
        [Test]
        public async Task Enable_OnHotReloadedLocalFunctionOfLoopClosure_CapturesInstanceAndEnclosingScopes()
        {
            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            const string compiledBody =
                "public int ComputeWithPrivate(int delta)\n        {\n"
                + "            return _secret + delta;\n"
                + "        }";
            Assert.That(onDisk, Does.Contain(compiledBody), "Precondition: ComputeWithPrivate body must exist.");
            string editedSource = onDisk.Replace(
                compiledBody,
                "public int ComputeWithPrivate(int delta)\n        {\n"
                + "            int total = 0;\n"
                + "            for (int j = 0; j < 1; j++)\n            {\n"
                + "                Func<int> read = () => j;\n"
                + "                int Local()\n                {\n"
                + "                    int loopSum = _secret + delta + j;\n"
                + "                    return loopSum;\n"
                + "                }\n\n"
                + "                total += Local() + read();\n"
                + "            }\n\n"
                + "            return total;\n"
                + "        }",
                StringComparison.Ordinal);
            int enableLine = FindLineNumber(editedSource, "return loopSum;");
            Assert.That(enableLine, Is.GreaterThan(0));

            await HotReloadFromEditedSourceAsync(editedSource, "ContractLoopClosureLocalFunction.cs");

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enable.Success, Is.True, enable.Message + " / " + enable.RecommendedNextAction);
            Assert.That(enable.RetargetedToHotReloadPatch, Is.True);
            Assert.That(enable.ResolvedLine, Is.GreaterThan(0));

            HotReloadE2EFixture fixture = new HotReloadE2EFixture();
            Assert.That(fixture.ComputeWithPrivate(5), Is.EqualTo(fixture.SecretForAssert + 5));

            UloopPausePointSnapshot status = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(status.IsHit, Is.True);
            Assert.That(status.CapturedVariables.Any(v => v.Name == "this"), Is.True, FormatCaptured(status));
            Assert.That(
                status.CapturedVariables.Any(v => v.Name == "_secret" && v.Scope == UloopCapturedVariableScope.InstanceField),
                Is.True,
                FormatCaptured(status));
            Assert.That(
                status.CapturedVariables.Any(v => v.Name == "delta" && v.Value == "5"),
                Is.True,
                FormatCaptured(status));
            Assert.That(
                status.CapturedVariables.Any(v => v.Name == "j" && v.Value == "0"),
                Is.True,
                FormatCaptured(status));
            Assert.That(
                status.CapturedVariables.Any(v => v.Name == HotReloadShimMethodLookup.ShimReceiverParameterName),
                Is.False,
                FormatCaptured(status));
            // Read from the registry: the enable response turns an empty list into null.
            Assert.That(status.NotCapturableVariables, Is.Empty);
        }

        /// <summary>
        /// What: RevertAll after enable on a hot-reloaded async body restores instrumentation
        /// onto the compiled MoveNext and hits with the original (non-edited) return value.
        /// </summary>
        [Test]
        public async Task RevertAll_AfterEnableOnHotReloadedAsyncBody_RestoresAndHitsOriginal()
        {
            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            string editedSource = onDisk.Replace(
                "public async Task<int> AsyncPrivateFieldAndMethod(int delta)\n        {\n"
                + "            await Task.Yield();\n"
                + "            return _secret + delta;\n"
                + "        }",
                "public async Task<int> AsyncPrivateFieldAndMethod(int delta)\n        {\n"
                + "            await Task.Yield();\n"
                + "            return _secret + delta + 100;\n"
                + "        }",
                StringComparison.Ordinal);
            Assert.That(editedSource, Is.Not.EqualTo(onDisk));
            int enableLine = FindLineNumber(editedSource, "return _secret + delta + 100;");
            Assert.That(enableLine, Is.GreaterThan(0));

            await HotReloadFromEditedSourceAsync(editedSource, "ContractAsyncRestore.cs");

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enable.Success, Is.True, enable.Message + " / " + enable.RecommendedNextAction);
            Assert.That(enable.RetargetedToHotReloadPatch, Is.True);

            HotReloadCompositionRoot.Services.Patcher.RevertAll();

            UloopPausePointSnapshot afterRevert = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(afterRevert.SuppressedByHotReload, Is.False);
            Assert.That(afterRevert.RetargetedToHotReloadPatch, Is.False);

            HotReloadE2EFixture fixture = new HotReloadE2EFixture();
            int result = await fixture.AsyncPrivateFieldAndMethod(5);
            Assert.That(result, Is.EqualTo(fixture.SecretForAssert + 5));
            Assert.That(UloopPausePointRegistry.GetStatus(enable.Id).IsHit, Is.True);
        }

        /// <summary>
        /// What: Patching via synthetic resolution onto a hot-reload patched method whose shim was
        /// registered without an edited span returns MethodPatchedByHotReload with the refusal
        /// that names no line range, since a 0-0 range would send the caller to a line that does
        /// not exist.
        /// </summary>
        [Test]
        public void Patch_OnHotReloadedMethod_ReturnsMethodPatchedByHotReloadWithoutARangeWhenTheShimHasNoEditedSpan()
        {
            MethodInfo original = AccessTools.Method(
                typeof(HotReloadPausePointContractFixture),
                nameof(HotReloadPausePointContractFixture.ReplaceableCompute));
            MethodInfo shim = AccessTools.Method(
                typeof(HotReloadPausePointContractShims),
                nameof(HotReloadPausePointContractShims.ReplaceableCompute__shim0));

            Assert.That(
                new HotReloadDomainTestAccess().ApplyPatch(original, shim, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs").Success,
                Is.True);

            const int requestedLine = 42;
            SourcePausePointPatchResult result = SourcePausePointPatcher.Patch(
                "contract-reject-on-patched",
                BuildSyntheticResolution(original, instructionIndex: 5000),
                normalizedFile: "Assets/Tests/Fixture.cs",
                requestedLine: requestedLine);

            Assert.That(result.Success, Is.False);
            Assert.That(
                result.FailureReason,
                Is.EqualTo(SourcePausePointPatchFailureReason.MethodPatchedByHotReload));
            Assert.That(
                result.ErrorMessage,
                Is.EqualTo(
                    string.Format(
                        SourcePausePointConstants.HotReloadPatchedMethodWithoutSpanRefusalMessageFormat,
                        requestedLine,
                        nameof(HotReloadPausePointContractFixture) + "."
                        + nameof(HotReloadPausePointContractFixture.ReplaceableCompute))));
            Assert.That(
                result.Hint,
                Is.EqualTo(SourcePausePointConstants.HotReloadPatchedMethodWithoutSpanRefusalNextAction));
        }

        /// <summary>
        /// What: enable on an unedited method in a hot-reloaded file still uses the compiled
        /// resolver (NotInPatchedMethod fallthrough) and hits.
        /// </summary>
        [Test]
        public async Task Enable_UneditedMethod_InHotReloadedFile_FallsThroughAndHits()
        {
            string editedSource = BuildEditedComputeWithBoostedLocal();
            await HotReloadFromEditedSourceAsync(editedSource, "ContractFallthroughUnedited.cs");

            // CallsMissingHelper is never part of the ComputeWithPrivate edit, so shim lookup
            // must NotInPatchedMethod-fall through to the compiled ScriptAssemblies resolver.
            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            int enableLine = FindLineNumber(onDisk, "return value;");
            Assert.That(enableLine, Is.GreaterThan(0));

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(
                enable.Success,
                Is.True,
                enable.ErrorCode + " / " + enable.Message + " / " + enable.RecommendedNextAction);

            HotReloadE2EFixture fixture = new HotReloadE2EFixture();
            Assert.That(fixture.CallsMissingHelper(9), Is.EqualTo(9));
            Assert.That(UloopPausePointRegistry.GetStatus(enable.Id).IsHit, Is.True);
        }

        /// <summary>
        /// What: After RevertAll, Patching a pause point onto the previously patched method
        /// succeeds, proving the rejection is not permanent.
        /// </summary>
        [Test]
        public void Patch_AfterRevertAll_Succeeds()
        {
            MethodInfo original = AccessTools.Method(
                typeof(HotReloadPausePointContractFixture),
                nameof(HotReloadPausePointContractFixture.ReplaceableCompute));
            MethodInfo shim = AccessTools.Method(
                typeof(HotReloadPausePointContractShims),
                nameof(HotReloadPausePointContractShims.ReplaceableCompute__shim0));

            Assert.That(
                new HotReloadDomainTestAccess().ApplyPatch(original, shim, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs").Success,
                Is.True);
            HotReloadCompositionRoot.Services.Patcher.RevertAll();

            SourcePausePointResolution resolution = BuildSyntheticResolution(original, instructionIndex: 0);
            SourcePausePointPatchResult result = SourcePausePointPatcher.Patch(
                "contract-ok-after-revert",
                resolution);

            Assert.That(result.Success, Is.True, result.ErrorMessage);
        }

        /// <summary>
        /// What: a synthetic Apply without shim registration cannot retarget, so Apply still
        /// succeeds and the armed marker is reported SuppressedByHotReload.
        /// </summary>
        [Test]
        public void Apply_MethodWithDeepArmedMarker_SucceedsAndSuppresses()
        {
            const string id = "contract-deep-suppress";
            MethodInfo original = AccessTools.Method(
                typeof(HotReloadPausePointDeepFixture),
                nameof(HotReloadPausePointDeepFixture.DeepStatements));
            MethodInfo shim = AccessTools.Method(
                typeof(HotReloadPausePointContractShims),
                nameof(HotReloadPausePointContractShims.DeepStatements__shim0));

            UloopPausePointRegistry.Enable(id, 30);
            Assert.That(
                SourcePausePointPatcher.Patch(
                    id,
                    BuildSyntheticResolution(original, instructionIndex: 10),
                    normalizedFile: "Assets/Tests/Fixture.cs",
                    requestedLine: 1).Success,
                Is.True);

            HotReloadPatchResult applyResult = new HotReloadDomainTestAccess().ApplyPatch(
                original, shim, HotReloadPatchShape.Delegation, "Assets/Tests/Fixture.cs");
            Assert.That(applyResult.Success, Is.True, applyResult.ErrorMessage);
            Assert.That(UloopPausePointRegistry.GetStatus(id).SuppressedByHotReload, Is.True);
            Assert.That(
                UloopPausePointRegistry.GetStatus(id).SuppressedByHotReloadReason,
                Is.Not.Null.And.Not.Empty);
        }

        /// <summary>
        /// What: after two markers are retargeted onto a shim body, unpatching one sibling leaves
        /// the survivor firing on the edited body.
        /// </summary>
        [Test]
        public async Task Unpatch_SiblingMarker_WhileHotReloadPatched_SurvivorStillHits()
        {
            string editedSource = BuildEditedComputeWithBoostedLocal();
            int lineBoosted = FindLineNumber(editedSource, "int boosted = _secret + delta + 100;");
            int lineReturn = FindLineNumber(editedSource, "return boosted;");
            Assert.That(lineBoosted, Is.GreaterThan(0));
            Assert.That(lineReturn, Is.GreaterThan(lineBoosted));
            await HotReloadFromEditedSourceAsync(editedSource, "ContractSiblingSurvivor.cs");

            PausePointResponse enableBoosted = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = lineBoosted,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            PausePointResponse enableReturn = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = lineReturn,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enableBoosted.Success, Is.True, enableBoosted.Message);
            Assert.That(enableReturn.Success, Is.True, enableReturn.Message);

            Assert.DoesNotThrow(() => SourcePausePointPatcher.Unpatch(enableBoosted.Id));

            HotReloadE2EFixture fixture = new HotReloadE2EFixture();
            int result = fixture.ComputeWithPrivate(5);
            Assert.That(result, Is.EqualTo(fixture.SecretForAssert + 5 + 100));
            Assert.That(UloopPausePointRegistry.GetStatus(enableReturn.Id).IsHit, Is.True);
            Assert.That(UloopPausePointRegistry.GetStatus(enableBoosted.Id).IsHit, Is.False);
        }

        /// <summary>
        /// What: RevertAll restores instrumentation onto the compiled body, clears retargeted,
        /// and the marker hits with the original (non-edited) return value.
        /// </summary>
        [Test]
        public async Task RevertAll_RestoresArmedMarkerInstrumentation()
        {
            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            int enableLine = FindLineNumber(onDisk, "return _secret + delta;");
            Assert.That(enableLine, Is.GreaterThan(0));

            PausePointResponse enable = new PausePointUseCase().Enable(new EnablePausePointSchema
            {
                File = FixtureProjectRelativePath,
                Line = enableLine,
                TimeoutSeconds = 30,
                Mode = UloopPausePointCaptureMode.Continuous
            });
            Assert.That(enable.Success, Is.True, enable.Message);

            await HotReloadFromEditedSourceAsync(
                BuildEditedComputePlusHundred(onDisk),
                "ContractRestoreAfterRevert.cs");
            Assert.That(UloopPausePointRegistry.GetStatus(enable.Id).RetargetedToHotReloadPatch, Is.True);

            HotReloadCompositionRoot.Services.Patcher.RevertAll();

            HotReloadE2EFixture fixture = new HotReloadE2EFixture();
            int result = fixture.ComputeWithPrivate(5);
            Assert.That(result, Is.EqualTo(fixture.SecretForAssert + 5));

            UloopPausePointSnapshot status = UloopPausePointRegistry.GetStatus(enable.Id);
            Assert.That(status.SuppressedByHotReload, Is.False);
            Assert.That(status.RetargetedToHotReloadPatch, Is.False);
            Assert.That(status.IsHit, Is.True);
            Assert.That(status.HitCount, Is.EqualTo(1));
        }

        private static SourcePausePointResolution BuildSyntheticResolution(
            MethodBase method,
            int instructionIndex)
        {
            return new SourcePausePointResolution(
                method.Module.Assembly.GetName().Name,
                method.Module.ModuleVersionId.ToString(),
                method.MetadataToken,
                method.ToString(),
                method.IsStatic,
                method.DeclaringType.IsValueType,
                instructionIndex,
                0,
                SourcePausePointSnapshotTiming.PreLine,
                1,
                1,
                0,
                0,
                Array.Empty<SourcePausePointLocalVariable>(),
                Array.Empty<SourcePausePointParameter>(),
                Array.Empty<string>());
        }

        private static string BuildEditedComputePlusHundred(string onDisk)
        {
            string edited = onDisk.Replace(
                "public int ComputeWithPrivate(int delta)\n        {\n            return _secret + delta;\n        }",
                "public int ComputeWithPrivate(int delta)\n        {\n            return _secret + delta + 100;\n        }",
                StringComparison.Ordinal);
            Assert.That(edited, Is.Not.EqualTo(onDisk));
            return edited;
        }

        private static string BuildEditedComputeWithBoostedLocal()
        {
            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            const string original =
                "public int ComputeWithPrivate(int delta)\n        {\n            return _secret + delta;\n        }";
            // Why the loop: Roslyn can elide a trivial local (`int x = …; return x;`) from both
            // IL and PDB; the loop keeps `boosted` as a real capturable slot for the LocalBuilder assert.
            const string replacement =
                "public int ComputeWithPrivate(int delta)\n        {\n"
                + "            int boosted = _secret + delta + 100;\n"
                + "            for (int i = 0; i < 1; i++)\n"
                + "            {\n"
                + "                boosted += i;\n"
                + "            }\n"
                + "\n"
                + "            return boosted;\n"
                + "        }";
            string edited = onDisk.Replace(original, replacement, StringComparison.Ordinal);
            Assert.That(edited, Is.Not.EqualTo(onDisk));
            return edited;
        }

        private static string BuildEditedComputeWithPrecedingStringLocal()
        {
            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            const string original =
                "public int ComputeWithPrivate(int delta)\n        {\n            return _secret + delta;\n        }";
            // Why no loop: an earlier assignment still has its final value when capture runs two
            // instructions early (the transplant preamble). The string must be stored on the
            // statement immediately before return so a preamble-offset bug captures null.
            const string replacement =
                "public int ComputeWithPrivate(int delta)\n        {\n"
                + "            string tagged = \"patched-tag\";\n"
                + "            return tagged.Length;\n"
                + "        }";
            string edited = onDisk.Replace(original, replacement, StringComparison.Ordinal);
            Assert.That(edited, Is.Not.EqualTo(onDisk));
            return edited;
        }

        private static string BuildEditedSummarizeCellsWithBoostedTotal()
        {
            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            // Why keep cells assigned then read once: Release optimization drops that slot from
            // PDB locals; the test asserts both names survive after Debug shim compilation.
            const string original =
                "public int SummarizeCells()\n        {\n            IReadOnlyList<int> cells = BuildCells();\n            int total = cells.Count;\n            return total;\n        }";
            const string replacement =
                "public int SummarizeCells()\n        {\n            IReadOnlyList<int> cells = BuildCells();\n            int total = cells.Count + 1;\n            return total;\n        }";
            string edited = onDisk.Replace(original, replacement, StringComparison.Ordinal);
            Assert.That(edited, Is.Not.EqualTo(onDisk));
            return edited;
        }

        private static string BuildEditedLambdaPrivate()
        {
            string onDisk = File.ReadAllText(ResolveFixtureAbsolutePath());
            string edited = onDisk.Replace(
                "Func<int, bool> pred = v => v < _secret;\n            return pred(threshold) ? 1 : 0;",
                "Func<int, bool> pred = v => v < (_secret + 100);\n            return pred(threshold) ? 7 : 0;",
                StringComparison.Ordinal);
            Assert.That(edited, Is.Not.EqualTo(onDisk));
            return edited;
        }

        private static async Task HotReloadFromEditedSourceAsync(string editedSource, string fileName)
        {
            await HotReloadApplyFromEditedSourceAsync(editedSource, fileName);
        }

        private static async Task<HotReloadResponse> HotReloadApplyFromEditedSourceAsync(
            string editedSource,
            string fileName)
        {
            string fixturePath = ResolveFixtureAbsolutePath();
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string directory = Path.Combine(projectRoot, HotReloadConstants.TestSourcesRelativeDirectory);
            Directory.CreateDirectory(directory);
            string editedPath = Path.Combine(directory, fileName);
            File.WriteAllText(editedPath, editedSource);

            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { fixturePath },
                editedPath,
                CancellationToken.None);
            Assert.That(
                result.Methods.Any(m => m.Kind == HotReloadMethodOutcomeKind.Failed),
                Is.False,
                FormatHotReloadOutcomes(result));
            Assert.That(
                result.Methods.Any(m =>
                    m.Kind == HotReloadMethodOutcomeKind.Patched
                    || m.Kind == HotReloadMethodOutcomeKind.AlreadyActive),
                Is.True,
                FormatHotReloadOutcomes(result));
            return HotReloadTool.BuildApplyResponse(result);
        }

        private static string ResolveFixtureAbsolutePath()
        {
            return Path.GetFullPath(
                Path.Combine(
                    Application.dataPath,
                    "Tests",
                    "Editor",
                    "HotReload",
                    "HotReloadE2EFixtures.cs"));
        }

        private static int FindLineNumber(string source, string fragment)
        {
            string[] lines = source.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
            for (int index = 0; index < lines.Length; index++)
            {
                if (lines[index].Contains(fragment, StringComparison.Ordinal))
                {
                    return index + 1;
                }
            }

            return -1;
        }

        private static string FormatCaptured(UloopPausePointSnapshot status)
        {
            List<string> lines = new List<string>();
            foreach (UloopCapturedVariable variable in status.CapturedVariables)
            {
                lines.Add(variable.Name + "=" + variable.Value);
            }

            return string.Join(", ", lines);
        }

        private static string FormatHotReloadOutcomes(HotReloadOrchestratorResult result)
        {
            List<string> lines = new List<string>();
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                lines.Add(outcome.Kind + " " + outcome.Method + " :: " + outcome.Reason);
            }

            return string.Join("\n", lines);
        }

        private sealed class FakePausePointPauseController : IUloopPausePointPauseController
        {
            public int PauseCount { get; private set; }
            public bool IsPlaying => true;
            public bool IsPaused => PauseCount > 0;

            public void Pause()
            {
                PauseCount++;
            }

            public void Resume()
            {
                PauseCount = 0;
            }
        }
    }

    /// <summary>
    /// NoInlining fixture used only by the hot-reload / pause-point contract tests.
    /// </summary>
    public class HotReloadPausePointContractFixture
    {
        // Why NoInlining: patch-target fixtures must not be inlined into the test method
        // that was JIT-compiled before the patch was applied.
        [MethodImpl(MethodImplOptions.NoInlining)]
        public int ReplaceableCompute(int delta)
        {
            return -1 * delta;
        }
    }

    /// <summary>
    /// NoInlining fixture with enough independent statements for a deep InstructionIndex arm.
    /// </summary>
    public class HotReloadPausePointDeepFixture
    {
        // Why NoInlining: patch-target fixtures must not be inlined into the test method
        // that was JIT-compiled before the patch was applied.
        [MethodImpl(MethodImplOptions.NoInlining)]
        public int DeepStatements()
        {
            int a = 1;
            int b = 2;
            int c = 3;
            int d = 4;
            int e = 5;
            int f = 6;
            int g = 7;
            int h = 8;
            int i = 9;
            int j = 10;
            int k = 11;
            int l = 12;
            return a + b + c + d + e + f + g + h + i + j + k + l;
        }
    }

    /// <summary>
    /// Hand-written transplant / delegation shims for the contract fixtures.
    /// </summary>
    public static class HotReloadPausePointContractShims
    {
        public static int ReplaceableCompute__shim0(HotReloadPausePointContractFixture instance, int delta)
        {
            return delta + 42;
        }

        public static int DeepStatements__shim0(HotReloadPausePointDeepFixture instance)
        {
            return 99;
        }
    }
}
