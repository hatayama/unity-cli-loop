using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

using HarmonyLib;
using NUnit.Framework;

using UnityEditor.Compilation;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Covers what is rebuilt after a method was patched, and how the callers left over are named.
    /// </summary>
    public class HotReloadInlinedCallersTests
    {
        private const string FixtureLabel =
            "io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload.HotReloadInlinedCallersTests+CallerFixture.";

        /// <summary>
        /// What: the callers of a short method, and those behind a caller that is short itself, are
        /// rebuilt after its first edit only, because the JIT does not copy it again.
        /// </summary>
        [Test]
        public async Task Refresh_ShortMethodPatchedTwice_RebuildsItsCallersOnce()
        {
            IgnoreOutsideRelease();
            RecordingHarmony harmony = new RecordingHarmony();
            HotReloadInlinedCallers inlinedCallers = Create(harmony);

            string firstWarning = await RefreshAfterPatchOfAsync(inlinedCallers, nameof(CallerFixture.Short));
            string[] rebuiltFirst = harmony.TakeRebuilt();
            string secondWarning = await RefreshAfterPatchOfAsync(inlinedCallers, nameof(CallerFixture.Short));

            Assert.That(
                rebuiltFirst,
                Is.EquivalentTo(new[]
                {
                    nameof(CallerFixture.CallsBoth),
                    nameof(CallerFixture.ShortCaller),
                    nameof(CallerFixture.BehindShortCaller)
                }));
            Assert.That(harmony.TakeRebuilt(), Is.Empty);
            Assert.That(firstWarning, Is.Null);
            Assert.That(secondWarning, Is.Null);
        }

        /// <summary>
        /// What: callers that cannot be rebuilt are named in order at every edit of the short method,
        /// also the one behind a caller that is short itself, and not when it was not edited.
        /// </summary>
        [Test]
        public async Task Refresh_CallersThatCannotBeRebuilt_AreNamedWheneverTheMethodWasPatched()
        {
            IgnoreOutsideRelease();
            HotReloadInlinedCallers inlinedCallers = Create(new RecordingHarmony(
                nameof(CallerFixture.CallsBoth),
                nameof(CallerFixture.BehindShortCaller)));

            string first = await RefreshAfterPatchOfAsync(inlinedCallers, nameof(CallerFixture.Short));
            string withoutAnEdit = await RefreshAsync(inlinedCallers);
            string second = await RefreshAfterPatchOfAsync(inlinedCallers, nameof(CallerFixture.Short));

            Assert.That(
                first,
                Does.StartWith(
                    "2 callers may keep running the old body of " + FixtureLabel + "Short() until 'uloop compile': "
                    + FixtureLabel + "BehindShortCaller(System.Int32), " + FixtureLabel + "CallsBoth(System.Int32). "));
            Assert.That(withoutAnEdit, Is.Null);
            Assert.That(second, Is.EqualTo(first));
        }

        /// <summary>
        /// What: a method that hot reload edited before and that cannot be rebuilt is named like a
        /// caller, because nothing reads whether its edited body calls the short method. The short
        /// method, which is edited as well, is no caller of itself.
        /// </summary>
        [Test]
        public async Task Refresh_EditedMethodThatCannotBeRebuilt_IsNamed()
        {
            IgnoreOutsideRelease();
            RecordingHarmony harmony = new RecordingHarmony(
                nameof(CallerFixture.Short),
                nameof(CallerFixture.EditedBefore));
            HotReloadInlinedCallers inlinedCallers =
                CreateWithEdited(harmony, nameof(CallerFixture.Short), nameof(CallerFixture.EditedBefore));

            string warning = await RefreshAfterPatchOfAsync(inlinedCallers, nameof(CallerFixture.Short));

            Assert.That(
                warning,
                Does.StartWith(
                    "1 caller may keep running the old body of " + FixtureLabel + "Short() until 'uloop compile': "
                    + FixtureLabel + "EditedBefore(System.Int32). "));
        }

        /// <summary>
        /// What: nothing is rebuilt for a method that is too long to be copied.
        /// </summary>
        [Test]
        public async Task Refresh_LongMethodPatched_RebuildsNothing()
        {
            RecordingHarmony harmony = new RecordingHarmony();

            string warning = await RefreshAfterPatchOfAsync(Create(harmony), nameof(CallerFixture.Long));

            Assert.That(harmony.TakeRebuilt(), Is.Empty);
            Assert.That(warning, Is.Null);
        }

        /// <summary>
        /// What: the warning says what the reader has to do, and names five callers at most.
        /// </summary>
        [TestCase(1, "1 caller may keep running the old body of A.Edited() until 'uloop compile': C0(). ")]
        [TestCase(5, "5 callers may keep running the old body of A.Edited() until 'uloop compile': C0(), C1(), C2(), C3(), C4(). ")]
        [TestCase(7, "7 callers may keep running the old body of A.Edited() until 'uloop compile': C0(), C1(), C2(), C3(), C4() and 2 more. ")]
        public void FormatWarning_NamesFiveCallersAtMost(int callerCount, string expectedStart)
        {
            string warning = HotReloadInlinedCallers.FormatWarning(
                new[] { "A.Edited()" },
                Enumerable.Range(0, callerCount).Select(index => "C" + index + "()").ToArray());

            Assert.That(warning, Does.StartWith(expectedStart));
        }

        // Why Ignore, not Assume: batchmode -runTests exits with 2 on an inconclusive test even when
        // nothing failed, which fails the CI job that runs the Editor directly under Debug.
        private static void IgnoreOutsideRelease()
        {
            if (CompilationPipeline.codeOptimization != CodeOptimization.Release)
            {
                Assert.Ignore("The JIT copies bodies into their callers in Release only.");
            }
        }

        private static HotReloadInlinedCallers Create(IHotReloadHarmony harmony)
        {
            return CreateWithEdited(harmony);
        }

        private static HotReloadInlinedCallers CreateWithEdited(IHotReloadHarmony harmony, params string[] methodNames)
        {
            HotReloadDomain domain = HotReloadCompositionRoot.CreateProductionDomain();
            HotReloadFileGeneration generation = domain.BeginGeneration(
                "Assets/Edited.cs",
                new byte[] { 1 },
                null,
                typeof(CallerFixture).Assembly,
                "Edited.shim.cs",
                "sha");
            foreach (MethodInfo method in methodNames.Select(FindFixtureMethod))
            {
                generation.RegisterShimMethod(method, new HotReloadShimMethodEntry(method, false, 1, 2));
                generation.BeginPatch(method, method);
                generation.CommitPatch(method);
            }

            return new HotReloadInlinedCallers(domain, new HotReloadPatcher(domain, harmony));
        }

        private static Task<string> RefreshAfterPatchOfAsync(HotReloadInlinedCallers inlinedCallers, string methodName)
        {
            inlinedCallers.NotePatched(FindFixtureMethod(methodName));
            return RefreshAsync(inlinedCallers);
        }

        private static MethodInfo FindFixtureMethod(string name)
        {
            return typeof(CallerFixture).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        }

        private static async Task<string> RefreshAsync(HotReloadInlinedCallers inlinedCallers)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            using HotReloadCompiledCallersRun run =
                await HotReloadCompositionRoot.Services.CompiledCallers.BeginRunAsync();
            return inlinedCallers.Refresh(projectRoot, run, "test");
        }

        /// <summary>
        /// Records which methods would be rebuilt, and changes none. Fails for the refused ones.
        /// </summary>
        private sealed class RecordingHarmony : IHotReloadHarmony
        {
            private readonly string[] _refused;
            private readonly List<string> _rebuilt = new List<string>();

            internal RecordingHarmony(params string[] refused)
            {
                _refused = refused;
            }

            internal string[] TakeRebuilt()
            {
                string[] taken = _rebuilt.ToArray();
                _rebuilt.Clear();
                return taken;
            }

            public void Patch(MethodBase original, HarmonyMethod transpiler)
            {
                throw new NotSupportedException();
            }

            public void Rebuild(MethodBase original)
            {
                if (_refused.Contains(original.Name))
                {
                    throw new InvalidOperationException("rebuild refused");
                }

                _rebuilt.Add(original.Name);
            }

            public void Unpatch(MethodBase original, HarmonyPatchType patchType, string harmonyId)
            {
                throw new NotSupportedException();
            }

            public void UnpatchAll(string harmonyId)
            {
                throw new NotSupportedException();
            }
        }

        private static class CallerFixture
        {
            internal static int Short()
            {
                return 1;
            }

            internal static int Long(int value)
            {
                int sum = value * 2 + value * 3 + value * 5 + value * 7;
                for (int index = 0; index < 3; index++)
                {
                    sum += index * value;
                }

                return sum + 1;
            }

            // The bodies below are too long to be copied unless their name says otherwise.
            internal static int CallsBoth(int value)
            {
                int sum = Long(value) * 2 + Long(value + 1) * 3 + Long(value + 2) * 5;
                for (int index = 0; index < 3; index++)
                {
                    sum += Short() * value;
                }

                return sum;
            }

            internal static int BehindCallsBoth(int value)
            {
                return CallsBoth(value);
            }

            internal static int ShortCaller()
            {
                return Short();
            }

            internal static int BehindShortCaller(int value)
            {
                int sum = Long(value) * 2 + Long(value + 1) * 3 + Long(value + 2) * 5;
                for (int index = 0; index < 3; index++)
                {
                    sum += ShortCaller() * value;
                }

                return sum;
            }

            internal static int BehindBehindShortCaller(int value)
            {
                return BehindShortCaller(value);
            }

            // As it was compiled. What an edit made of it is not in the compiled code.
            internal static int EditedBefore(int value)
            {
                return Long(value);
            }
        }
    }
}
