using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

using HarmonyLib;
using NUnit.Framework;

using Newtonsoft.Json.Linq;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// EditMode coverage for <see cref="HotReloadPatcher"/> transplant apply / revert / re-apply.
    /// </summary>
    public class HotReloadPatcherTests
    {
        private HotReloadDomainTestScope _scope;

        [SetUp]
        public void SetUp()
        {
            _scope = new HotReloadDomainTestScope();
        }

        [TearDown]
        public void TearDown()
        {
            _scope.Dispose();
        }

        /// <summary>
        /// Real Harmony for every call except the unpatch a test wants to see fail, so the
        /// transpiler under test is genuinely live while the rebuild is refused.
        /// </summary>
        private sealed class RefusingUnpatchHarmony : IHotReloadHarmony
        {
            private readonly IHotReloadHarmony _inner;

            internal RefusingUnpatchHarmony(IHotReloadHarmony inner)
            {
                _inner = inner;
            }

            internal bool RefuseUnpatch { get; set; }

            public void Patch(MethodBase original, HarmonyMethod transpiler)
            {
                _inner.Patch(original, transpiler);
            }

            public void Rebuild(MethodBase original)
            {
                _inner.Rebuild(original);
            }

            public void Unpatch(MethodBase original, HarmonyPatchType patchType, string harmonyId)
            {
                if (RefuseUnpatch)
                {
                    throw new InvalidOperationException("rebuild failed");
                }

                _inner.Unpatch(original, patchType, harmonyId);
            }

            public void UnpatchAll(string harmonyId)
            {
                _inner.UnpatchAll(harmonyId);
            }
        }

        private static RefusingUnpatchHarmony CreateRefusingUnpatchHarmony()
        {
            return new RefusingUnpatchHarmony(
                new HotReloadHarmonyGateway(new Harmony(HotReloadConstants.HarmonyId)));
        }

        private static IDisposable BeginReplacementWith(IHotReloadHarmony harmony)
        {
            HotReloadPackageRootCapture packageRootCapture = new HotReloadPackageRootCapture();
            packageRootCapture.CaptureCurrent();
            return HotReloadCompositionRoot.BeginReplacement(
                HotReloadCompositionRoot.CreateServices(
                    HotReloadCompositionRoot.CreateProductionDomain(),
                    harmony,
                    packageRootCapture,
                    new HotReloadEditorStateSnapshotCapture(),
                    TransformWorkerHost.Shared,
                    HotReloadGroupProcessorDependencies.CreateProduction,
                    new HotReloadApplicationPlayModeQuery(),
                    HotReloadSourceSnapshotCaptureTestDoubles.CompletingSynchronously(() => true),
                    HotReloadWarmUpTestDoubles.CreateInert(),
                    HotReloadCompiledCallers.CreateProduction()));
        }

        /// <summary>
        /// What: transplanting a handwritten instance shim changes the method's return value.
        /// </summary>
        [Test]
        public void Apply_InstanceReturnValueShim_ChangesBehavior()
        {
            MethodInfo original = AccessTools.Method(
                typeof(HotReloadCoreFixture), nameof(HotReloadCoreFixture.ReplaceableCompute));
            MethodInfo shim = AccessTools.Method(
                typeof(HotReloadHandwrittenShims), nameof(HotReloadHandwrittenShims.ReplaceableCompute__shim0));

            HotReloadCoreFixture fixture = new HotReloadCoreFixture();
            Assert.That(fixture.ReplaceableCompute(5), Is.EqualTo(-5), "Precondition: original sentinel body.");

            HotReloadPatchResult result = new HotReloadDomainTestAccess().ApplyPatch(
                original, shim, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs");
            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(fixture.ReplaceableCompute(5), Is.EqualTo(47));
        }

        /// <summary>
        /// What: a delegate created before the patch, such as a subscribed event handler, runs the new
        /// body afterwards.
        /// </summary>
        [Test]
        public void Apply_DelegateCreatedBeforeThePatch_RunsTheNewBody()
        {
            MethodInfo original = AccessTools.Method(
                typeof(HotReloadCoreFixture), nameof(HotReloadCoreFixture.ReplaceableCompute));
            MethodInfo shim = AccessTools.Method(
                typeof(HotReloadHandwrittenShims), nameof(HotReloadHandwrittenShims.ReplaceableCompute__shim0));
            Func<int, int> compute = new HotReloadCoreFixture().ReplaceableCompute;
            Assert.That(compute(5), Is.EqualTo(-5), "Precondition: original sentinel body.");

            HotReloadPatchResult result = new HotReloadDomainTestAccess().ApplyPatch(
                original, shim, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs");

            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(compute(5), Is.EqualTo(47));
        }

        /// <summary>
        /// What: a static shim transplant changes StaticPing's return value.
        /// </summary>
        [Test]
        public void Apply_StaticShim_ChangesBehavior()
        {
            MethodInfo original = AccessTools.Method(
                typeof(HotReloadCoreFixture), nameof(HotReloadCoreFixture.StaticPing));
            MethodInfo shim = AccessTools.Method(
                typeof(HotReloadHandwrittenShims), nameof(HotReloadHandwrittenShims.StaticPing__shim0));

            Assert.That(HotReloadCoreFixture.StaticPing(), Is.EqualTo("original"));
            HotReloadPatchResult result = new HotReloadDomainTestAccess().ApplyPatch(
                original, shim, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs");
            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(HotReloadCoreFixture.StaticPing(), Is.EqualTo("patched"));
        }

        /// <summary>
        /// What: a void instance shim transplant runs and mutates instance state.
        /// </summary>
        [Test]
        public void Apply_VoidInstanceShim_ChangesBehavior()
        {
            MethodInfo original = AccessTools.Method(
                typeof(HotReloadCoreFixture), nameof(HotReloadCoreFixture.VoidBump));
            MethodInfo shim = AccessTools.Method(
                typeof(HotReloadHandwrittenShims), nameof(HotReloadHandwrittenShims.VoidBump__shim0));

            HotReloadCoreFixture fixture = new HotReloadCoreFixture();
            fixture.VoidBump();
            Assert.That(fixture.VoidHits, Is.EqualTo(-1), "Precondition: original void body.");

            HotReloadPatchResult result = new HotReloadDomainTestAccess().ApplyPatch(
                original, shim, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs");
            Assert.That(result.Success, Is.True, result.ErrorMessage);
            fixture.VoidBump();
            Assert.That(fixture.VoidHits, Is.EqualTo(7));
        }

        /// <summary>
        /// What: RevertAll restores the original method body and clears the ledger.
        /// </summary>
        [Test]
        public void RevertAll_RestoresOriginalBehavior()
        {
            MethodInfo original = AccessTools.Method(
                typeof(HotReloadCoreFixture), nameof(HotReloadCoreFixture.ReplaceableCompute));
            MethodInfo shim = AccessTools.Method(
                typeof(HotReloadHandwrittenShims), nameof(HotReloadHandwrittenShims.ReplaceableCompute__shim0));

            HotReloadCoreFixture fixture = new HotReloadCoreFixture();
            Assert.That(
                new HotReloadDomainTestAccess().ApplyPatch(original, shim, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs").Success,
                Is.True);
            Assert.That(fixture.ReplaceableCompute(5), Is.EqualTo(47));

            HotReloadCompositionRoot.Services.Patcher.RevertAll();
            Assert.That(HotReloadCompositionRoot.Services.Patcher.ActivePatchCount, Is.EqualTo(0));
            Assert.That(fixture.ReplaceableCompute(5), Is.EqualTo(-5));
        }

        /// <summary>
        /// What: RevertAll clears the added-field side table and the added-field name ledger
        /// so instance/static values reinitialize and pause-point lookups return empty.
        /// </summary>
        [Test]
        public void RevertAll_ClearsAddedFieldStore()
        {
            object host = new object();
            string instanceKey = HotReloadAddedFieldStore.FormatFieldKey("Host", "count");
            string staticKey = HotReloadAddedFieldStore.FormatFieldKey("Host", "seed");
            HotReloadAddedFieldStore.Set(host, instanceKey, 1);
            HotReloadAddedFieldStore.SetStatic(staticKey, 2);
            new HotReloadDomainTestAccess().ReplaceAddedFields(
                "Assets/Tests/Editor/HotReload/Host.cs",
                new[] { "Host.count" });

            HotReloadCompositionRoot.Services.Patcher.RevertAll();

            Assert.That(HotReloadAddedFieldStore.GetOrInit(host, instanceKey, () => 10), Is.EqualTo(10));
            Assert.That(HotReloadAddedFieldStore.GetOrInitStatic(staticKey, () => 20), Is.EqualTo(20));
            Assert.That(HotReloadCompositionRoot.Services.Domain.GetAddedFieldsForType("Host"), Is.Empty);
        }

        /// <summary>
        /// What: RevertAll runs the domain-scoped store reset, so no change stays counted and
        /// no added field stays described.
        /// </summary>
        [Test]
        public void RevertAll_RunsTheDomainStoreReset()
        {
            new HotReloadDomainTestAccess().ReplaceAddedFields(
                "Assets/Tests/Editor/HotReload/PatcherResetHost.cs",
                new[] { "PatcherResetHost.count" });

            HotReloadCompositionRoot.Services.Patcher.RevertAll();

            Assert.That(HotReloadCompositionRoot.Services.Patcher.ActiveChangeCount, Is.EqualTo(0));
            Assert.That(HotReloadCompositionRoot.Services.Domain.DescribeAddedFields(), Is.Empty);
        }

        /// <summary>
        /// What: DescribeActivePatches lists the patched fixture method after Apply and is empty
        /// after RevertAll.
        /// </summary>
        [Test]
        public void DescribeActivePatches_AfterApply_ListsFixture_AndClearsAfterRevertAll()
        {
            MethodInfo original = AccessTools.Method(
                typeof(HotReloadCoreFixture), nameof(HotReloadCoreFixture.ReplaceableCompute));
            MethodInfo shim = AccessTools.Method(
                typeof(HotReloadHandwrittenShims), nameof(HotReloadHandwrittenShims.ReplaceableCompute__shim0));

            Assert.That(
                new HotReloadDomainTestAccess().ApplyPatch(
                    original, shim, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs").Success,
                Is.True);

            IReadOnlyList<HotReloadActivePatchInfo> afterApply = HotReloadCompositionRoot.Services.Patcher.DescribeActivePatches();
            Assert.That(afterApply.Count, Is.EqualTo(1));
            Assert.That(
                afterApply[0].MethodKey,
                Does.Contain(nameof(HotReloadCoreFixture)).And.Contain(nameof(HotReloadCoreFixture.ReplaceableCompute)));
            Assert.That(afterApply[0].FilePath, Is.EqualTo("Assets/Tests/Fixture.cs"));

            HotReloadCompositionRoot.Services.Patcher.RevertAll();
            IReadOnlyList<HotReloadActivePatchInfo> afterRevert = HotReloadCompositionRoot.Services.Patcher.DescribeActivePatches();
            Assert.That(afterRevert, Is.Empty);
        }

        /// <summary>
        /// What: applying a second transplant to the same method leaves exactly one owned transpiler.
        /// </summary>
        [Test]
        public void Apply_Twice_LeavesSingleTranspiler()
        {
            MethodInfo original = AccessTools.Method(
                typeof(HotReloadCoreFixture), nameof(HotReloadCoreFixture.ReplaceableCompute));
            MethodInfo shim0 = AccessTools.Method(
                typeof(HotReloadHandwrittenShims), nameof(HotReloadHandwrittenShims.ReplaceableCompute__shim0));
            MethodInfo shim1 = AccessTools.Method(
                typeof(HotReloadHandwrittenShims), nameof(HotReloadHandwrittenShims.ReplaceableCompute__shim1));

            HotReloadCoreFixture fixture = new HotReloadCoreFixture();
            Assert.That(
                new HotReloadDomainTestAccess().ApplyPatch(original, shim0, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs").Success,
                Is.True);
            Assert.That(fixture.ReplaceableCompute(1), Is.EqualTo(43));

            Assert.That(
                new HotReloadDomainTestAccess().ApplyPatch(original, shim1, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs").Success,
                Is.True);
            Assert.That(fixture.ReplaceableCompute(1), Is.EqualTo(100));

            Patches patchInfo = Harmony.GetPatchInfo(original);
            Assert.That(patchInfo, Is.Not.Null);
            Patch[] ownedTranspilers = patchInfo.Transpilers
                .Where(patch => patch.owner == HotReloadConstants.HarmonyId)
                .ToArray();
            Assert.That(ownedTranspilers.Length, Is.EqualTo(1), "Re-apply must not stack hot-reload transpilers.");
            Assert.That(HotReloadCompositionRoot.Services.Patcher.ActivePatchCount, Is.EqualTo(1));
        }

        /// <summary>
        /// What: value-type methods are rejected before Harmony is invoked.
        /// </summary>
        [Test]
        public void Apply_ValueTypeMethod_IsRejected()
        {
            MethodInfo original = AccessTools.Method(typeof(HotReloadValueTypeFixture), nameof(HotReloadValueTypeFixture.Compute));
            MethodInfo shim = AccessTools.Method(
                typeof(HotReloadHandwrittenShims), nameof(HotReloadHandwrittenShims.ReplaceableCompute__shim0));

            HotReloadPatchResult result = new HotReloadDomainTestAccess().ApplyPatch(
                original, shim, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs");
            Assert.That(result.Success, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(HotReloadPatchFailureReason.UnpatchableValueType));
        }

        /// <summary>
        /// What: a JIT-legal async shim applied via Delegation changes the await result, and
        /// RevertAll restores the original sentinel body.
        /// </summary>
        [Test]
        public async Task Apply_DelegationAsyncShim_ChangesBehaviorAndReverts()
        {
            MethodInfo original = AccessTools.Method(
                typeof(HotReloadCoreFixture), nameof(HotReloadCoreFixture.ReplaceableComputeAsync));
            MethodInfo shim = AccessTools.Method(
                typeof(HotReloadHandwrittenShims),
                nameof(HotReloadHandwrittenShims.ReplaceableComputeAsync__shim0));

            HotReloadCoreFixture fixture = new HotReloadCoreFixture();
            Assert.That(
                await fixture.ReplaceableComputeAsync(5),
                Is.EqualTo(-5),
                "Precondition: original async sentinel body.");

            HotReloadPatchResult result = new HotReloadDomainTestAccess().ApplyPatch(
                original, shim, HotReloadPatchShape.Delegation, "Assets/Tests/Fixture.cs");
            Assert.That(result.Success, Is.True, result.ErrorMessage);
            Assert.That(await fixture.ReplaceableComputeAsync(5), Is.EqualTo(10 + 5 + 1));

            HotReloadCompositionRoot.Services.Patcher.RevertAll();
            Assert.That(HotReloadCompositionRoot.Services.Patcher.ActivePatchCount, Is.EqualTo(0));
            Assert.That(await fixture.ReplaceableComputeAsync(5), Is.EqualTo(-5));
        }

        [DllImport("__Internal")]
        private static extern int ExternShimStub(int value);

        /// <summary>
        /// What: an apply-time engine failure (here: a body-less extern shim whose
        /// transplant JIT-compiles to invalid IL) returns a per-method Failure instead
        /// of throwing, and leaves no ledger entry or active patch behind.
        /// </summary>
        [Test]
        public void Apply_UnreadableShim_ReturnsFailureAndKeepsLedgerClean()
        {
            MethodInfo original = AccessTools.Method(
                typeof(HotReloadCoreFixture), nameof(HotReloadCoreFixture.ReplaceableCompute));
            MethodInfo shim = AccessTools.Method(
                typeof(HotReloadPatcherTests), nameof(ExternShimStub));

            HotReloadPatchResult result = new HotReloadDomainTestAccess().ApplyPatch(
                original, shim, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs");

            Assert.That(result.Success, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(HotReloadPatchFailureReason.ApplyFailed));
            Assert.That(result.ErrorMessage, Does.Contain("ReplaceableCompute"));
            Assert.That(HotReloadCompositionRoot.Services.Patcher.ActivePatchCount, Is.EqualTo(0));

            HotReloadCoreFixture fixture = new HotReloadCoreFixture();
            Assert.That(fixture.ReplaceableCompute(5), Is.EqualTo(-5), "Original body must survive.");
        }

        /// <summary>
        /// What: each call into a transplanted body increments the invocation registry, --status
        /// reports that count, and RevertAll clears it (removing the IL Increment would leave 0).
        /// </summary>
        [Test]
        public async Task Apply_ThenInvoke_IncrementsStatusCount_AndRevertAllClears()
        {
            MethodInfo original = AccessTools.Method(
                typeof(HotReloadCoreFixture), nameof(HotReloadCoreFixture.ReplaceableCompute));
            MethodInfo shim = AccessTools.Method(
                typeof(HotReloadHandwrittenShims), nameof(HotReloadHandwrittenShims.ReplaceableCompute__shim0));
            string methodKey = HotReloadMethodKeys.FormatMethodLabel(original);

            Assert.That(HotReloadInvocationRegistry.GetCount(methodKey), Is.EqualTo(0L));
            Assert.That(
                new HotReloadDomainTestAccess().ApplyPatch(original, shim, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs").Success,
                Is.True);
            Assert.That(
                HotReloadInvocationRegistry.GetCount(methodKey),
                Is.EqualTo(0L),
                "Count must stay 0 until the patched body actually runs.");

            HotReloadCoreFixture fixture = new HotReloadCoreFixture();
            Assert.That(fixture.ReplaceableCompute(5), Is.EqualTo(47));
            Assert.That(fixture.ReplaceableCompute(5), Is.EqualTo(47));
            Assert.That(HotReloadInvocationRegistry.GetCount(methodKey), Is.EqualTo(2L));

            HotReloadTool tool = new HotReloadTool();
            UnityCliLoopToolResponse baseResponse = await tool.ExecuteAsync(
                new JObject { ["Status"] = true },
                CancellationToken.None);
            HotReloadResponse status = baseResponse as HotReloadResponse;
            Assert.That(status, Is.Not.Null);
            Assert.That(status.Success, Is.True);
            Assert.That(status.Methods.Count, Is.EqualTo(1));
            Assert.That(status.Methods[0].Method, Is.EqualTo(methodKey));
            Assert.That(status.Methods[0].InvocationCount, Is.EqualTo(2L));

            HotReloadCompositionRoot.Services.Patcher.RevertAll();
            Assert.That(HotReloadInvocationRegistry.GetCount(methodKey), Is.EqualTo(0L));
            Assert.That(HotReloadCompositionRoot.Services.Patcher.DescribeActivePatches(), Is.Empty);
        }

        /// <summary>
        /// What: re-applying a patch removes the previous invocation count so status does not
        /// keep pre-reapply totals.
        /// </summary>
        [Test]
        public void Apply_Twice_ResetsInvocationCount()
        {
            MethodInfo original = AccessTools.Method(
                typeof(HotReloadCoreFixture), nameof(HotReloadCoreFixture.ReplaceableCompute));
            MethodInfo shim0 = AccessTools.Method(
                typeof(HotReloadHandwrittenShims), nameof(HotReloadHandwrittenShims.ReplaceableCompute__shim0));
            MethodInfo shim1 = AccessTools.Method(
                typeof(HotReloadHandwrittenShims), nameof(HotReloadHandwrittenShims.ReplaceableCompute__shim1));
            string methodKey = HotReloadMethodKeys.FormatMethodLabel(original);

            HotReloadCoreFixture fixture = new HotReloadCoreFixture();
            Assert.That(
                new HotReloadDomainTestAccess().ApplyPatch(original, shim0, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs").Success,
                Is.True);
            Assert.That(fixture.ReplaceableCompute(1), Is.EqualTo(43));
            Assert.That(fixture.ReplaceableCompute(1), Is.EqualTo(43));
            Assert.That(HotReloadInvocationRegistry.GetCount(methodKey), Is.EqualTo(2L));

            Assert.That(
                new HotReloadDomainTestAccess().ApplyPatch(original, shim1, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs").Success,
                Is.True);
            Assert.That(
                HotReloadInvocationRegistry.GetCount(methodKey),
                Is.EqualTo(0L),
                "Re-apply must drop the prior generation's count.");
            Assert.That(fixture.ReplaceableCompute(1), Is.EqualTo(100));
            Assert.That(HotReloadInvocationRegistry.GetCount(methodKey), Is.EqualTo(1L));
        }

        /// <summary>
        /// What: FormatMethodKey includes parameter type strings so overloads do not share a
        /// counter key (name-only keys would merge counts across Compute(int) and Compute(string)).
        /// </summary>
        [Test]
        public void FormatMethodKey_DistinguishesOverloadsByParameterTypes()
        {
            MethodInfo intOverload = AccessTools.Method(
                typeof(HotReloadOverloadKeyFixture),
                nameof(HotReloadOverloadKeyFixture.Compute),
                new[] { typeof(int) });
            MethodInfo stringOverload = AccessTools.Method(
                typeof(HotReloadOverloadKeyFixture),
                nameof(HotReloadOverloadKeyFixture.Compute),
                new[] { typeof(string) });

            string intKey = HotReloadMethodKeys.FormatMethodLabel(intOverload);
            string stringKey = HotReloadMethodKeys.FormatMethodLabel(stringOverload);

            Assert.That(intKey, Is.Not.EqualTo(stringKey));
            Assert.That(intKey, Does.Contain("System.Int32"));
            Assert.That(stringKey, Does.Contain("System.String"));
        }

        /// <summary>
        /// What: constructed generic parameters are spelled the way metadata spells them, with the
        /// type arguments in angle brackets, never with Type.ToString's square brackets or the
        /// assembly-qualified FullName (which would embed Version/PublicKeyToken).
        /// </summary>
        [Test]
        public void FormatMethodKey_ConstructedGenericParameter_UsesMetadataSpellingWithoutAssemblyQualification()
        {
            MethodInfo take = AccessTools.Method(
                typeof(HotReloadGenericKeyFixture),
                nameof(HotReloadGenericKeyFixture.Take));
            string key = HotReloadMethodKeys.FormatMethodLabel(take);

            Assert.That(key, Does.Contain("System.Collections.Generic.List`1<System.Int32>"));
            Assert.That(key, Does.Contain("System.Collections.Generic.Dictionary`2<System.String,System.Int32>"));
            Assert.That(key, Does.Not.Contain("Version="));
            Assert.That(key, Does.Not.Contain("PublicKeyToken="));
            Assert.That(key, Does.Not.Contain("mscorlib"));
            Assert.That(key, Does.Not.Contain("[["));
        }

        /// <summary>
        /// What: worker-shaped FormatMethodLabelParts matches FormatMethodLabel(MethodBase) so apply
        /// Methods[].Method and --status Active rows use the same label (including '()' and
        /// Cecil '/' → reflection '+' nested separators).
        /// </summary>
        [Test]
        public void FormatMethodLabelParts_MatchesFormatMethodLabel_IncludingNestedCecilSeparators()
        {
            MethodInfo original = AccessTools.Method(
                typeof(HotReloadCoreFixture), nameof(HotReloadCoreFixture.ReplaceableCompute));
            string fromMethod = HotReloadMethodKeys.FormatMethodLabel(original);
            string fromParts = HotReloadMethodKeys.FormatMethodLabelParts(
                new HotReloadMetadataTypeName(typeof(HotReloadCoreFixture).FullName),
                nameof(HotReloadCoreFixture.ReplaceableCompute),
                new[] { typeof(int).ToString() },
                genericArity: 0);

            Assert.That(fromParts, Is.EqualTo(fromMethod));
            Assert.That(fromParts, Does.EndWith("(System.Int32)"));

            MethodInfo nested = AccessTools.Method(
                typeof(HotReloadNestedKeyFixture.Inner),
                nameof(HotReloadNestedKeyFixture.Inner.Ping));
            string nestedFromMethod = HotReloadMethodKeys.FormatMethodLabel(nested);
            string cecilStyleTypeName = typeof(HotReloadNestedKeyFixture.Inner).FullName.Replace('+', '/');
            string nestedFromParts = HotReloadMethodKeys.FormatMethodLabelParts(
                new HotReloadMetadataTypeName(cecilStyleTypeName),
                nameof(HotReloadNestedKeyFixture.Inner.Ping),
                System.Array.Empty<string>(),
                genericArity: 0);

            Assert.That(nestedFromParts, Is.EqualTo(nestedFromMethod));
            Assert.That(nestedFromParts, Does.Contain("+Inner.Ping()"));
            Assert.That(nestedFromParts, Does.Not.Contain("/Inner"));
        }

        /// <summary>
        /// What: a Harmony rebuild failure while reverting is contained as that method's failure
        /// and keeps the still-patched method in the ledger, and a later revert of the same
        /// method succeeds once the rebuild works again.
        /// </summary>
        [Test]
        public void Revert_WhenHarmonyCannotRebuild_ContainsTheFailureAndKeepsRevertingOthers()
        {
            MethodInfo failing = AccessTools.Method(
                typeof(HotReloadCoreFixture), nameof(HotReloadCoreFixture.ReplaceableCompute));
            MethodInfo failingShim = AccessTools.Method(
                typeof(HotReloadHandwrittenShims), nameof(HotReloadHandwrittenShims.ReplaceableCompute__shim0));
            MethodInfo surviving = AccessTools.Method(
                typeof(HotReloadCoreFixture), nameof(HotReloadCoreFixture.StaticPing));
            MethodInfo survivingShim = AccessTools.Method(
                typeof(HotReloadHandwrittenShims), nameof(HotReloadHandwrittenShims.StaticPing__shim0));
            string failingKey = HotReloadMethodKeys.FormatMethodLabel(failing);
            RefusingUnpatchHarmony harmony = CreateRefusingUnpatchHarmony();
            using (BeginReplacementWith(harmony))
            {
                try
                {
                    Assert.That(
                        new HotReloadDomainTestAccess().ApplyPatch(failing, failingShim, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs").Success,
                        Is.True);
                    Assert.That(
                        new HotReloadDomainTestAccess().ApplyPatch(surviving, survivingShim, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs").Success,
                        Is.True);
                    Assert.That(HotReloadCompositionRoot.Services.Patcher.ActivePatchCount, Is.EqualTo(2));

                    harmony.RefuseUnpatch = true;
                    HotReloadRevertOutcome failedOutcome =
                        HotReloadCompositionRoot.Services.Patcher.Revert(failing, out string failureReason);
                    harmony.RefuseUnpatch = false;

                    Assert.That(failedOutcome, Is.EqualTo(HotReloadRevertOutcome.UnpatchFailed));
                    Assert.That(failureReason, Does.Contain("rebuild failed"));
                    Assert.That(
                        HotReloadCompositionRoot.Services.Patcher.ActivePatchCount,
                        Is.EqualTo(2),
                        "The transpiler is still live, so the ledger must keep describing it.");
                    Assert.That(
                        HotReloadCompositionRoot.Services.Patcher.DescribeActivePatches().Select(patch => patch.MethodKey),
                        Does.Contain(failingKey),
                        "Status has to keep reporting a patch Harmony could not remove.");
                    Assert.That(
                        HotReloadCompositionRoot.Services.Patcher.Revert(failing, out string _),
                        Is.EqualTo(HotReloadRevertOutcome.Reverted),
                        "Once the rebuild works, the retained entry must revert instead of reporting NotPatched.");
                    Assert.That(HotReloadCompositionRoot.Services.Patcher.ActivePatchCount, Is.EqualTo(1));
                    Assert.That(
                        HotReloadCompositionRoot.Services.Patcher.Revert(surviving, out string _),
                        Is.EqualTo(HotReloadRevertOutcome.Reverted),
                        "A contained revert failure must not stop the remaining methods from reverting.");
                }
                finally
                {
                    harmony.RefuseUnpatch = false;
                    HotReloadCompositionRoot.Services.Patcher.RevertAll();
                }
            }
        }

        /// <summary>
        /// What: a Harmony rebuild failure while reverting leaves the method's generation holding
        /// the patch whole, including the transplant locals and preamble length that pause point
        /// reads when it joins the shim chain.
        /// </summary>
        [Test]
        public void Revert_WhenHarmonyCannotRebuild_KeepsTheLivePatchInItsGeneration()
        {
            MethodInfo failing = AccessTools.Method(
                typeof(HotReloadCoreFixture), nameof(HotReloadCoreFixture.ReplaceableCompute));
            MethodInfo failingShim = AccessTools.Method(
                typeof(HotReloadHandwrittenShims), nameof(HotReloadHandwrittenShims.ReplaceableCompute__shim0));
            RefusingUnpatchHarmony harmony = CreateRefusingUnpatchHarmony();
            using (BeginReplacementWith(harmony))
            {
                try
                {
                    Assert.That(
                        new HotReloadDomainTestAccess().ApplyPatch(failing, failingShim, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs").Success,
                        Is.True);
                    Assert.That(
                        HotReloadPausePointCoordination.HotReloadSide.GetTransplantLocals(failing),
                        Is.Not.Null,
                        "A transplant apply must record the shim locals the test then checks are retained.");

                    harmony.RefuseUnpatch = true;
                    Assert.That(
                        HotReloadCompositionRoot.Services.Patcher.Revert(failing, out string _),
                        Is.EqualTo(HotReloadRevertOutcome.UnpatchFailed));
                    harmony.RefuseUnpatch = false;

                    HotReloadFileGeneration generation =
                        HotReloadCompositionRoot.Services.Domain.FindGenerationForMethod(failing);
                    Assert.That(generation, Is.Not.Null, "The refused revert must leave the method claimed.");
                    Assert.That(generation.IsPatchActive(failing), Is.True);
                    Assert.That(
                        HotReloadPausePointCoordination.HotReloadSide.GetTransplantLocals(failing),
                        Is.Not.Null,
                        "The transpiler is still live, so pause point must still find its transplant locals.");
                    Assert.That(
                        HotReloadPausePointCoordination.HotReloadSide.GetTransplantPreambleLength(failing),
                        Is.GreaterThan(0),
                        "The retained patch must keep the preamble length pause point offsets against.");
                }
                finally
                {
                    harmony.RefuseUnpatch = false;
                    HotReloadCompositionRoot.Services.Patcher.RevertAll();
                }
            }
        }

        /// <summary>
        /// What: Revert(method) clears that method's invocation count (RevertAll is not required).
        /// </summary>
        [Test]
        public void Revert_ClearsInvocationCountForThatMethod()
        {
            MethodInfo original = AccessTools.Method(
                typeof(HotReloadCoreFixture), nameof(HotReloadCoreFixture.ReplaceableCompute));
            MethodInfo shim = AccessTools.Method(
                typeof(HotReloadHandwrittenShims), nameof(HotReloadHandwrittenShims.ReplaceableCompute__shim0));
            string methodKey = HotReloadMethodKeys.FormatMethodLabel(original);

            HotReloadCoreFixture fixture = new HotReloadCoreFixture();
            Assert.That(
                new HotReloadDomainTestAccess().ApplyPatch(original, shim, HotReloadPatchShape.Transplant, "Assets/Tests/Fixture.cs").Success,
                Is.True);
            Assert.That(fixture.ReplaceableCompute(5), Is.EqualTo(47));
            Assert.That(HotReloadInvocationRegistry.GetCount(methodKey), Is.EqualTo(1L));

            Assert.That(
                HotReloadCompositionRoot.Services.Patcher.Revert(original, out string _),
                Is.EqualTo(HotReloadRevertOutcome.Reverted));
            Assert.That(HotReloadInvocationRegistry.GetCount(methodKey), Is.EqualTo(0L));
            Assert.That(fixture.ReplaceableCompute(5), Is.EqualTo(-5));
        }
    }

    /// <summary>
    /// Struct fixture used only to assert the value-type rejection path.
    /// </summary>
    public struct HotReloadValueTypeFixture
    {
        public int Compute(int delta)
        {
            return delta;
        }
    }

    /// <summary>
    /// Overload pair used only to assert FormatMethodKey distinguishes parameter types.
    /// </summary>
    public sealed class HotReloadOverloadKeyFixture
    {
        public int Compute(int delta)
        {
            return delta;
        }

        public int Compute(string label)
        {
            return label == null ? 0 : label.Length;
        }
    }

    /// <summary>
    /// Nested type used only to assert Cecil '/' labels normalize to reflection '+'.
    /// </summary>
    public sealed class HotReloadNestedKeyFixture
    {
        public sealed class Inner
        {
            public int Ping()
            {
                return 1;
            }
        }
    }

    /// <summary>
    /// Constructed-generic parameters used only to assert FormatMethodKey omits assembly quals.
    /// </summary>
    public sealed class HotReloadGenericKeyFixture
    {
        public void Take(
            System.Collections.Generic.List<int> values,
            System.Collections.Generic.Dictionary<string, int> byName)
        {
        }
    }
}
