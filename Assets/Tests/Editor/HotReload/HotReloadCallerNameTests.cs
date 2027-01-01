using System.IO;
using System.Threading;
using System.Threading.Tasks;

using NUnit.Framework;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Covers parameters that the compiler fills with the name of the calling member. A patch runs
    /// under a name of its own, which no such parameter may receive.
    /// </summary>
    public sealed class HotReloadCallerNameTests
    {
        private const string HostFileName = "HotReloadCallerNameHost.cs";
        private const string MemberAnchor = "        public string Run()\n";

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
        /// What: a use that leaves the name out gives the edited method's own name, in every form of
        /// use, and one that gives a name keeps it.
        /// </summary>
        [TestCase("return HotReloadCallerNameTargets.NameOf();", "Run")]
        [TestCase("return HotReloadCallerNameTargets.NameOf(\"given\");", "given")]
        [TestCase("return HotReloadCallerNameTargets.NameAfter(1);", "1noneRun")]
        [TestCase("return HotReloadCallerNameTargets.NameAfter(1, \"a\");", "1aRun")]
        [TestCase("return HotReloadCallerNameTargets.NameAfter(text: \"a\", number: 1);", "1aRun")]
        [TestCase("return (string)HotReloadCallerNameTargets.ObjectOf();", "Run")]
        [TestCase("return 3.NameOn();", "3Run")]
        [TestCase("return \"a\".NameOn(\"b\");", "abRun")]
        [TestCase("return \"a\".NameOn(\"b\", \"c\");", "abc")]
        [TestCase("return \"a\".NameOn(3);", "a3")]
        [TestCase("return \"a\".NameOn(name: \"c\", text: \"b\");", "abc")]
        [TestCase("return HotReloadCallerNameTargets.NameOn(3);", "3Run")]
        [TestCase("return HotReloadCallerNameTargets.NameOf(HotReloadCallerNameTargets.NameAfter(1));", "1noneRun")]
        [TestCase("return new HotReloadCallerNameMade().Name;", "Run")]
        [TestCase("return new HotReloadCallerNameMade { Number = 1 }.Name;", "Run")]
        [TestCase("HotReloadCallerNameMade made = new(); return made.Name;", "Run")]
        [TestCase("return new HotReloadCallerNameMade()[2];", "2Run")]
        [TestCase("HotReloadCallerNameCall call = name => name; return call();", "Run")]
        [TestCase("Func<string> call = () => HotReloadCallerNameTargets.NameOf(); return call();", "Run")]
        [TestCase("string Call() => HotReloadCallerNameTargets.NameOf(); return Call();", "Run")]
        [TestCase("string Call([CallerMemberName] string name = \"\") => name; return Call();", "Run")]
        [TestCase("return AddedNameOf();", "Run")]
        [TestCase("return AddedCaller();", "AddedCaller")]
        [TestCase("return AddedTitle;", "AddedTitle")]
        public async Task Run_NameLeftOutInAMethod_IsTheNameOfTheMethod(string body, string expected)
        {
            await ApplyAsync("Run", "return \"compiled Run\";", body);

            Assert.That(new HotReloadCallerNameHost().Run(), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: the accessors of a property give the name of the property, as the compiler does, and
        /// not the one of the accessor.
        /// </summary>
        [Test]
        public async Task Run_NameLeftOutInAPropertyAccessor_IsTheNameOfTheProperty()
        {
            await ApplyAsync("get_Title", "return \"compiled get\";", "return HotReloadCallerNameTargets.NameOf();");
            Assert.That(new HotReloadCallerNameHost().Title, Is.EqualTo("Title"));

            await ApplyAsync("set_Title", "Said = \"compiled set\";", "Said = value + HotReloadCallerNameTargets.NameOf();");
            HotReloadCallerNameHost host = new HotReloadCallerNameHost();
            host.Title = "new ";
            Assert.That(host.Said, Is.EqualTo("new Title"));
        }

        /// <summary>
        /// What: an indexer gives the name that it has in metadata.
        /// </summary>
        [Test]
        public async Task Run_NameLeftOutInAnIndexer_IsItsMetadataName()
        {
            await ApplyAsync("get_Item", "return \"compiled item\";", "return HotReloadCallerNameTargets.NameOf();");

            Assert.That(new HotReloadCallerNameHost()[0], Is.EqualTo("Item"));
        }

        /// <summary>
        /// What: an explicit interface implementation gives its name without the interface.
        /// </summary>
        [Test]
        public async Task Run_NameLeftOutInAnExplicitImplementation_IsTheNameInTheInterface()
        {
            await ApplyAsync("RunExplicitly", "return \"compiled RunExplicitly\";", "return HotReloadCallerNameTargets.NameOf();");

            IHotReloadCallerNameRunner<Task<string>> host = new HotReloadCallerNameHost();
            Assert.That(host.RunExplicitly(), Is.EqualTo("RunExplicitly"));
        }

        /// <summary>
        /// What: an async method gives its own name also after an await.
        /// </summary>
        [Test]
        public async Task Run_NameLeftOutInAnAsyncMethod_IsTheNameOfTheMethod()
        {
            await ApplyAsync(
                "RunAsync",
                "public Task<string> RunAsync()\n        {\n            return Task.FromResult(\"compiled RunAsync\");",
                "public async Task<string> RunAsync()\n        {\n            await Task.Yield(); return HotReloadCallerNameTargets.NameOf();");

            Assert.That(await new HotReloadCallerNameHost().RunAsync(), Is.EqualTo("RunAsync"));
        }

        // Edits one body, adds the members that the tests use, and expects the edit to be applied.
        private static async Task ApplyAsync(string methodName, string compiledBody, string editedBody)
        {
            string hostPath = Path.GetFullPath(
                Path.Combine(Application.dataPath, "Tests", "Editor", "HotReload", HostFileName));
            string onDisk = File.ReadAllText(hostPath);
            Assert.That(onDisk, Does.Contain(compiledBody), "Precondition: the body must be in the host.");
            Assert.That(onDisk, Does.Contain(MemberAnchor), "Precondition: the members need their place.");
            string edited = onDisk
                .Replace(compiledBody, editedBody)
                .Replace(
                    MemberAnchor,
                    "        private string AddedNameOf([CallerMemberName] string name = \"\") { return name; }\n\n"
                    + "        private string AddedCaller() { return HotReloadCallerNameTargets.NameOf(); }\n\n"
                    + "        private string AddedTitle { get { return HotReloadCallerNameTargets.NameOf(); } }\n\n"
                    + MemberAnchor);
            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath },
                HotReloadTestSourceWriter.WriteEditedSource("CallerName.cs", edited),
                CancellationToken.None);
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                if (outcome.Method.Contains("." + methodName + "("))
                {
                    Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
                    return;
                }
            }

            Assert.Fail("No row for " + methodName + ".");
        }
    }
}
