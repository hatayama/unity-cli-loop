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
        /// <summary>
        /// What: the callers of a short method are rebuilt after its first edit only, because the
        /// JIT does not copy it again.
        /// </summary>
        [Test]
        public async Task Refresh_ShortMethodPatchedTwice_RebuildsItsCallersOnce()
        {
            if (CompilationPipeline.codeOptimization != CodeOptimization.Release)
            {
                Assert.Ignore("The JIT copies bodies into their callers in Release only.");
            }

            RecordingHarmony harmony = new RecordingHarmony();
            HotReloadInlinedCallers inlinedCallers = Create(harmony);

            string firstWarning = await RefreshAfterPatchOfAsync(inlinedCallers, nameof(CallerFixture.Short));
            string[] rebuiltFirst = harmony.TakeRebuilt();
            string secondWarning = await RefreshAfterPatchOfAsync(inlinedCallers, nameof(CallerFixture.Short));

            Assert.That(rebuiltFirst, Is.EqualTo(new[] { nameof(CallerFixture.CallsBoth) }));
            Assert.That(harmony.TakeRebuilt(), Is.Empty);
            Assert.That(firstWarning, Is.Null);
            Assert.That(secondWarning, Is.Null);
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

        private static HotReloadInlinedCallers Create(IHotReloadHarmony harmony)
        {
            HotReloadDomain domain = HotReloadCompositionRoot.CreateProductionDomain();
            return new HotReloadInlinedCallers(domain, new HotReloadPatcher(domain, harmony));
        }

        private static async Task<string> RefreshAfterPatchOfAsync(HotReloadInlinedCallers inlinedCallers, string methodName)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            using HotReloadCompiledCallersRun run =
                await HotReloadCompositionRoot.Services.CompiledCallers.BeginRunAsync();
            inlinedCallers.NotePatched(
                typeof(CallerFixture).GetMethod(methodName, BindingFlags.Static | BindingFlags.NonPublic));
            return inlinedCallers.Refresh(projectRoot, run, "test");
        }

        /// <summary>Records which methods would be rebuilt, and changes none.</summary>
        private sealed class RecordingHarmony : IHotReloadHarmony
        {
            private readonly List<string> _rebuilt = new List<string>();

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

            internal static int CallsBoth(int value)
            {
                int sum = Long(value);
                for (int index = 0; index < 3; index++)
                {
                    sum += Short() * value;
                }

                return sum;
            }
        }
    }
}
