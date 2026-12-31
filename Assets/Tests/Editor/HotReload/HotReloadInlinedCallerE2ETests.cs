using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using UnityEditor.Compilation;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

using Assembly = System.Reflection.Assembly;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Edits a body the JIT copies into its callers and reads it back through callers that ran
    /// before the edit.
    /// </summary>
    public class HotReloadInlinedCallerE2ETests
    {
        private const string BodyFixturePath = "HotReload/HotReloadInlinedBodyFixture.cs";
        private const string EditedCallerFixturePath = "HotReload/HotReloadInlinedEditedCallerFixture.cs";
        private const string CrossAssemblyCallerFixturePath =
            "HotReloadCallSiteCrossAssembly/HotReloadInlinedCrossAssemblyCallerFixture.cs";
        private const string CrossAssemblyName = "UnityCLILoop.Tests.Editor.HotReload.CallSiteCrossAssembly";
        private const string CrossAssemblyCallerTypeName =
            "io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload.HotReloadInlinedCrossAssemblyCallerFixture";

        private HotReloadDomainTestScope _scope;

        [SetUp]
        public void SetUp()
        {
            // Why Ignore, not Assume: batchmode -runTests exits with 2 on an inconclusive test even when
            // nothing failed, which fails the CI job that runs the Editor directly under Debug.
            if (CompilationPipeline.codeOptimization != CodeOptimization.Release)
            {
                Assert.Ignore("The JIT copies bodies into their callers in Release only.");
            }

            _scope = new HotReloadDomainTestScope();
        }

        [TearDown]
        public void TearDown()
        {
            _scope?.Dispose();
            _scope = null;
        }

        /// <summary>
        /// What: an edit of a short body reaches callers of every shape that already ran, and the
        /// run has nothing to warn about.
        /// </summary>
        [Test]
        public async Task Run_EditedShortBody_ReachesEveryCallerThatAlreadyRan()
        {
            HotReloadInlinedCallerFixture fixture = new HotReloadInlinedCallerFixture();
            Func<int> closure = fixture.Closure(0);
            Dictionary<string, int> before = ReadEveryCaller(fixture, closure);
            Assert.That(before.Values.Distinct(), Is.EqualTo(new[] { 1 }), "Precondition: " + Describe(before));

            HotReloadOrchestratorResult result = await EditBodyAsync("int Probe => 1;", "int Probe => 2;");

            Dictionary<string, int> after = ReadEveryCaller(fixture, closure);
            Assert.That(after.Values.Distinct(), Is.EqualTo(new[] { 2 }), Describe(after));
            Assert.That(FindInliningWarnings(result), Is.Empty);
        }

        /// <summary>
        /// What: an edit reaches a caller that holds the body only through other short bodies.
        /// </summary>
        [Test]
        public async Task Run_EditedShortBody_ReachesACallerBehindOtherShortBodies()
        {
            Assert.That(HotReloadInlinedChainFixture.Read(), Is.EqualTo(1), "Precondition");

            await EditBodyAsync("int ChainProbe => 1;", "int ChainProbe => 2;");

            Assert.That(HotReloadInlinedChainFixture.Read(), Is.EqualTo(2));
        }

        /// <summary>
        /// What: an edit reaches the caller of a long body marked [AggressiveInlining].
        /// </summary>
        [Test]
        public async Task Run_EditedMarkedBody_ReachesACallerThatAlreadyRan()
        {
            Assert.That(HotReloadInlinedMarkedCallerFixture.Read(), Is.EqualTo(1), "Precondition");

            await EditBodyAsync("return sum + 1;", "return sum + 2;");

            Assert.That(HotReloadInlinedMarkedCallerFixture.Read(), Is.EqualTo(2));
        }

        /// <summary>
        /// What: a caller that holds copies of two bodies sees each edit when they are edited one
        /// after the other.
        /// </summary>
        [Test]
        public async Task Run_TwoBodiesOfOneCallerEditedInTurn_ReachesTheCallerEachTime()
        {
            Assert.That(HotReloadInlinedTwoBodiesFixture.Read(), Is.EqualTo(11), "Precondition");

            await EditBodyAsync("int FirstOfTwoProbes => 1;", "int FirstOfTwoProbes => 2;");
            Assert.That(HotReloadInlinedTwoBodiesFixture.Read(), Is.EqualTo(12));

            await EditBodyAsync("int SecondOfTwoProbes => 10;", "int SecondOfTwoProbes => 20;");
            Assert.That(HotReloadInlinedTwoBodiesFixture.Read(), Is.EqualTo(21));
        }

        /// <summary>
        /// What: an edit reaches the methods an earlier hot reload edited, in the same and in another
        /// assembly, and a lambda the game kept from that edit.
        /// </summary>
        [Test]
        public async Task Run_BodyOfCallersEditedBefore_ReachesThem()
        {
            await RunAsync(new Dictionary<string, string>
            {
                [EditedCallerFixturePath] = EditSource(
                    EditedCallerFixturePath,
                    ("return -1;", "return HotReloadInlinedBodyFixture.EditedCallerProbe;"),
                    ("() => -2;", "() => HotReloadInlinedBodyFixture.EditedCallerProbe;"),
                    ("return -4;", "return HotReloadInlinedBodyFixture.EditedCallerProbe;")),
                [CrossAssemblyCallerFixturePath] = EditSource(
                    CrossAssemblyCallerFixturePath,
                    ("return -5;", "return HotReloadInlinedBodyFixture.EditedCallerProbe;"))
            });
            Func<int> keptLambda = HotReloadInlinedEditedCallerFixture.MakeLambda();
            Assert.That(HotReloadInlinedEditedCallerFixture.Plain(), Is.EqualTo(1), "Precondition");
            Assert.That(keptLambda(), Is.EqualTo(1), "Precondition");
            Assert.That(HotReloadInlinedEditedCallerFixture.Synchronized(), Is.EqualTo(1), "Precondition");
            Assert.That(CallOtherAssembly("EditedBefore"), Is.EqualTo(1), "Precondition");

            await EditBodyAsync("int EditedCallerProbe => 1;", "int EditedCallerProbe => 2;");

            Assert.That(HotReloadInlinedEditedCallerFixture.Plain(), Is.EqualTo(2));
            Assert.That(keptLambda(), Is.EqualTo(2));
            Assert.That(HotReloadInlinedEditedCallerFixture.Synchronized(), Is.EqualTo(2));
            Assert.That(CallOtherAssembly("EditedBefore"), Is.EqualTo(2));
        }

        /// <summary>
        /// What: an edit reaches a caller edited in the same run, although the caller is patched first.
        /// </summary>
        [Test]
        public async Task Run_CallerAndBodyEditedTogether_ReachesTheCaller()
        {
            await RunAsync(new Dictionary<string, string>
            {
                [CrossAssemblyCallerFixturePath] = EditSource(
                    CrossAssemblyCallerFixturePath,
                    ("return -6;", "return HotReloadInlinedBodyFixture.SameRunProbe;")),
                [BodyFixturePath] = EditSource(
                    BodyFixturePath,
                    ("int SameRunProbe => 1;", "int SameRunProbe => 2;"))
            });

            Assert.That(CallOtherAssembly("EditedTogether"), Is.EqualTo(2));
        }

        /// <summary>
        /// What: an edit reaches a type that an earlier hot reload introduced.
        /// </summary>
        [Test]
        public async Task Run_BodyCalledByAnIntroducedType_ReachesThatType()
        {
            const string IntroducedType =
                "    internal static class HotReloadInlinedIntroducedCaller\n"
                + "    {\n"
                + "        internal static int Read()\n"
                + "        {\n"
                + "            return HotReloadInlinedBodyFixture.IntroducedCallerProbe;\n"
                + "        }\n"
                + "    }\n\n";
            await RunAsync(new Dictionary<string, string>
            {
                [EditedCallerFixturePath] = EditSource(
                    EditedCallerFixturePath,
                    ("return -3;", "return HotReloadInlinedIntroducedCaller.Read();"),
                    ("    /// <summary>\n    /// Methods the tests edit", IntroducedType + "    /// <summary>\n    /// Methods the tests edit"))
            });
            Assert.That(HotReloadInlinedEditedCallerFixture.ThroughIntroducedType(), Is.EqualTo(1), "Precondition");

            await EditBodyAsync("int IntroducedCallerProbe => 1;", "int IntroducedCallerProbe => 2;");

            Assert.That(HotReloadInlinedEditedCallerFixture.ThroughIntroducedType(), Is.EqualTo(2));
        }

        /// <summary>
        /// What: callers that cannot be rebuilt do not keep the edit from another caller, and every
        /// edit of the body names them.
        /// </summary>
        [Test]
        public async Task Run_CallersThatCannotBeRebuilt_AreNamedAtEveryEdit()
        {
            Assert.That(HotReloadInlinedGenericCallerFixture<string>.Read(), Is.EqualTo(1), "Precondition");
            Assert.That(HotReloadInlinedFilterCallerFixture.Read("not a number"), Is.EqualTo(1), "Precondition");
            Assert.That(HotReloadInlinedSynchronizedCallerFixture.Read(), Is.EqualTo(1), "Precondition");
            Assert.That(HotReloadInlinedCallerBesideStuckOnesFixture.Read(), Is.EqualTo(1), "Precondition");

            HotReloadOrchestratorResult first =
                await EditBodyAsync("int StuckCallerProbe => 1;", "int StuckCallerProbe => 2;");
            int afterFirst = HotReloadInlinedCallerBesideStuckOnesFixture.Read();
            HotReloadOrchestratorResult second =
                await EditBodyAsync("int StuckCallerProbe => 1;", "int StuckCallerProbe => 3;");
            int afterSecond = HotReloadInlinedCallerBesideStuckOnesFixture.Read();

            Assert.That(afterFirst, Is.EqualTo(2));
            Assert.That(afterSecond, Is.EqualTo(3));
            foreach (HotReloadOrchestratorResult result in new[] { first, second })
            {
                string warning = FindInliningWarnings(result).Single();
                Assert.That(warning, Does.Contain("get_StuckCallerProbe"));
                Assert.That(warning, Does.Contain("HotReloadInlinedGenericCallerFixture`1.Read"));
                Assert.That(warning, Does.Contain("HotReloadInlinedFilterCallerFixture.Read"));
                Assert.That(warning, Does.Contain("HotReloadInlinedSynchronizedCallerFixture.Read"));
                Assert.That(warning, Does.Not.Contain("HotReloadInlinedCallerBesideStuckOnesFixture"));
            }
        }

        private static Dictionary<string, int> ReadEveryCaller(HotReloadInlinedCallerFixture fixture, Func<int> closure)
        {
            HotReloadInlinedStructCallerFixture structCaller = new HotReloadInlinedStructCallerFixture();
            IEnumerator boxed = ((IEnumerable)structCaller).GetEnumerator();
            boxed.MoveNext();
            IEnumerator<int> iterator = HotReloadInlinedCallerFixture.Iterator();
            iterator.MoveNext();
            fixture.Setter = 0;
            fixture.ByReference(ref structCaller.Seen, out int byReference, 0);
            return new Dictionary<string, int>
            {
                ["constructor"] = new HotReloadInlinedCallerFixture().FromConstructor,
                ["lambda"] = HotReloadInlinedCallerFixture.Lambda(),
                ["closure"] = closure(),
                ["getter"] = fixture.Getter,
                ["setter"] = fixture.Setter,
                ["static method"] = HotReloadInlinedCallerFixture.Static(),
                ["instance method"] = fixture.Instance(),
                ["virtual method"] = fixture.Virtual(),
                ["override and its base"] = new HotReloadInlinedDerivedCallerFixture().Virtual() / 2,
                ["local function"] = fixture.LocalFunction(0),
                ["iterator"] = iterator.Current,
                ["async method"] = HotReloadInlinedCallerFixture.Async().Result,
                ["try, catch and finally"] = fixture.TryCatchFinally("not a number"),
                ["switch"] = fixture.Switch("probe"),
                ["by reference"] = byReference,
                ["large struct"] = (int)fixture.LargeStruct(0).First,
                ["nested type"] = HotReloadInlinedCallerFixture.Nested.Read(),
                ["struct method"] = structCaller.Read(),
                ["interface method of a struct"] = (int)boxed.Current,
                ["other assembly"] = CallOtherAssembly("Read")
            };
        }

        // The other assembly references this one, so it is reached by name.
        private static int CallOtherAssembly(string methodName)
        {
            Type caller = Assembly.Load(CrossAssemblyName).GetType(CrossAssemblyCallerTypeName, throwOnError: true);
            return (int)caller.GetMethod(methodName).Invoke(null, null);
        }

        private static async Task<HotReloadOrchestratorResult> EditBodyAsync(string compiled, string edited)
        {
            return await RunAsync(new Dictionary<string, string>
            {
                [BodyFixturePath] = EditSource(BodyFixturePath, (compiled, edited))
            });
        }

        private static string EditSource(string fixturePath, params (string Compiled, string Edited)[] edits)
        {
            string source = File.ReadAllText(ResolveFixturePath(fixturePath)).Replace("\r\n", "\n");
            foreach ((string Compiled, string Edited) edit in edits)
            {
                Assert.That(source, Does.Contain(edit.Compiled), "Precondition: the edit must change the source.");
                source = source.Replace(edit.Compiled, edit.Edited, StringComparison.Ordinal);
            }

            return source;
        }

        // Applies the edited sources, by the file they stand for, in the given order.
        private static async Task<HotReloadOrchestratorResult> RunAsync(Dictionary<string, string> editedSources)
        {
            Dictionary<string, string> overrides = editedSources.ToDictionary(
                pair => ResolveFixturePath(pair.Key),
                pair => HotReloadTestSourceWriter.WriteEditedSource(Path.GetFileName(pair.Key), pair.Value));
            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                overrides.Keys.ToArray(),
                null,
                CancellationToken.None,
                overrides);
            string report = string.Join(
                "\n",
                result.Methods.Select(outcome => outcome.Kind + " " + outcome.Method + " " + outcome.Reason)
                    .Concat(result.Warnings));
            Assert.That(
                result.Methods.Select(outcome => outcome.Kind),
                Has.Some.EqualTo(HotReloadMethodOutcomeKind.Patched)
                    .And.None.EqualTo(HotReloadMethodOutcomeKind.Failed)
                    .And.None.EqualTo(HotReloadMethodOutcomeKind.Skipped),
                report);
            return result;
        }

        private static string ResolveFixturePath(string pathBelowEditorTests)
        {
            return Path.GetFullPath(Path.Combine(Application.dataPath, "Tests", "Editor", pathBelowEditorTests));
        }

        private static List<string> FindInliningWarnings(HotReloadOrchestratorResult result)
        {
            return result.Warnings.Where(warning => warning.Contains("Mono JIT")).ToList();
        }

        private static string Describe(Dictionary<string, int> values)
        {
            return string.Join(", ", values.Select(pair => pair.Key + "=" + pair.Value));
        }
    }
}
