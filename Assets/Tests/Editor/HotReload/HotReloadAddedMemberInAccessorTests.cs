using System.IO;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Covers members that an edit adds and uses inside a lambda of a property accessor. Calls that
    /// no accessor delegate could carry show that they go to the added member directly.
    /// </summary>
    public sealed class HotReloadAddedMemberInAccessorTests
    {
        private const string HostFileName = "HotReloadMemberUseHost.cs";
        private const string MemberAnchor = "        public int OpenDetached\n";
        private const string ExtensionAnchor = "        public static int OpenExtension(";
        private const int Seed = 1000;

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
        }

        /// <summary>
        /// What: a lambda of a compiled property's getter calls an added method in any form.
        /// </summary>
        [TestCase("AddedOptional()", 4)]
        [TestCase("AddedOut(out int second) + second", 7)]
        [TestCase("this.AddedExtension()", 6)]
        public async Task Run_AddedMethodCalledInALambdaOfAGetter_IsApplied(string call, int expected)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "get_OpenDetached",
                "get { return 5; }",
                "get { System.Func<int> run = () => " + call + "; return run(); }");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(HotReloadMemberUseHost.WithSeed(Seed).OpenDetached, Is.EqualTo(expected));
        }

        /// <summary>
        /// What: a lambda of a getter reads an added property without an accessor, so it is applied
        /// also in a class that no accessor could name.
        /// </summary>
        [Test]
        public async Task Run_AddedPropertyReadInALambdaOfAGetterOfAHiddenClass_IsApplied()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "get_ReadInLambda",
                "public static int ReadInLambda => -4;",
                "private static int AddedStatic { get { return 8; } }\n\n"
                + "        public static int ReadInLambda { get { System.Func<int> run = () => AddedStatic; return run(); } }");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(HotReloadMemberUseHiddenReader.ReadInLambda, Is.EqualTo(8));
        }

        /// <summary>
        /// What: a lambda of an added property's getter calls an added method in any form too.
        /// </summary>
        [Test]
        public async Task Run_AddedMethodCalledInALambdaOfAnAddedGetter_IsApplied()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "InClosure",
                "return -1;",
                "return AddedDigits;");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            HotReloadMemberUseHost host = HotReloadMemberUseHost.WithSeed(Seed);
            Assert.That(host.InClosure(host), Is.EqualTo(4));
        }

        // Adds the members that the tests call, and edits one body.
        private static async Task<HotReloadMethodOutcome> RunEditedAsync(
            string methodName,
            string compiledBody,
            string editedBody)
        {
            string hostPath = Path.GetFullPath(
                Path.Combine(Application.dataPath, "Tests", "Editor", "HotReload", HostFileName));
            string onDisk = File.ReadAllText(hostPath);
            Assert.That(onDisk, Does.Contain(compiledBody), "Precondition: the body must be in the host.");
            Assert.That(onDisk, Does.Contain(MemberAnchor), "Precondition: the members need their place.");
            Assert.That(onDisk, Does.Contain(ExtensionAnchor), "Precondition: the extension needs its place.");
            string edited = onDisk
                .Replace(compiledBody, editedBody)
                .Replace(
                    MemberAnchor,
                    "        private int AddedOptional(int value = 4) { return value; }\n\n"
                    + "        private int AddedOut(out int second) { second = 3; return 4; }\n\n"
                    + "        private int AddedDigits { get { System.Func<int> run = () => AddedOptional(); return run(); } }\n\n"
                    + MemberAnchor)
                .Replace(
                    ExtensionAnchor,
                    "        internal static int AddedExtension(this HotReloadMemberUseHost host, int value = 6) { return value; }\n\n"
                    + ExtensionAnchor);
            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath },
                HotReloadTestSourceWriter.WriteEditedSource("AddedMemberInAccessor.cs", edited),
                CancellationToken.None);
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                if (outcome.Method.Contains("." + methodName + "("))
                {
                    return outcome;
                }
            }

            throw new AssertionException("No row for " + methodName + ".");
        }
    }
}
