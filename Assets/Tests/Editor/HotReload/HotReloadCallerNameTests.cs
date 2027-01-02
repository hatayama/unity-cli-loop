using System.IO;
using System.Linq;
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
        [TestCase("return HotReloadCallerNameTargets.NameAfter(number: 1, \"a\");", "1aRun")]
        [TestCase("return HotReloadCallerNameTargets.NameAfter(number: 1, \"a\", \"given\");", "1agiven")]
        [TestCase("return (string)HotReloadCallerNameTargets.ObjectOf();", "Run")]
        [TestCase("return 3.NameOn();", "3Run")]
        [TestCase("return \"a\".NameOn(\"b\");", "abRun")]
        [TestCase("return \"a\".NameOn(\"b\", \"c\");", "abc")]
        [TestCase("return \"a\".NameOn(3);", "a3")]
        [TestCase("return \"a\".NameOn(name: \"c\", text: \"b\");", "abc")]
        [TestCase("string text = \"a\"; return text?.NameOn(\"b\");", "abRun")]
        [TestCase("string text = \" a\"; return text?.Trim().NameOn(\"b\");", "abRun")]
        [TestCase("string text = \"a\"; return text?.NameOn(\"b\")?.NameOn(\"c\");", "abRuncRun")]
        [TestCase("int? number = 3; return number?.NameOn();", "3Run")]
        [TestCase("int number = 3; return number.NameOnRef();", "3Run")]
        [TestCase("return 3.NameOnIn();", "3Run")]
        [TestCase("return HotReloadCallerNameTargets.NameOn(3);", "3Run")]
        [TestCase("return HotReloadCallerNameTargets.NameOf(HotReloadCallerNameTargets.NameAfter(1));", "1noneRun")]
        [TestCase("return new HotReloadCallerNameMade().Name;", "Run")]
        [TestCase("return new HotReloadCallerNameMade { Number = 1 }.Name;", "Run")]
        [TestCase("HotReloadCallerNameMade made = new(); return made.Name;", "Run")]
        [TestCase("return new HotReloadCallerNameMade()[2];", "2Run")]
        [TestCase("return new HotReloadCallerNameMade(\"given\")[2];", "2Run")]
        [TestCase("HotReloadCallerNameMade made = new(); return made?[2];", "2Run")]
        [TestCase("HotReloadCallerNameMade made = new(\"given\"); return made?[2];", "2Run")]
        [TestCase("return new HotReloadCallerNameList { 1 }.Said;", "1Run")]
        [TestCase("return new HotReloadCallerNameList { { 1, \"given\" }, 2 }.Said;", "2Run")]
        [TestCase("return new HotReloadCallerNameList { [1] = 9 }.Said;", "1Run9")]
        [TestCase("return new HotReloadCallerNameOtherList { 1 }.Said;", "1Run")]
        [TestCase("var said = new System.Collections.Generic.List<string>(); using (new HotReloadCallerNameOtherScope(said)) { } return said[0];", "Run")]
        [TestCase("return from n in new HotReloadCallerNameList() select n;", "1Run")]
        [TestCase("return 3.NameOnDynamic();", "3Run")]
        [TestCase("HotReloadCallerNameCall call = name => name; return call();", "Run")]
        [TestCase("Func<string> call = () => HotReloadCallerNameTargets.NameOf(); return call();", "Run")]
        [TestCase("string Call() => HotReloadCallerNameTargets.NameOf(); return Call();", "Run")]
        [TestCase("string Call([CallerMemberName] string name = \"\") => name; return Call();", "Run")]
        [TestCase("string Call([CallerMemberName] string @event = \"\") => @event; return Call();", "Run")]
        [TestCase("return HotReloadCallerNameOther.NameInside();", "Run")]
        [TestCase("return 3.NameInsideOn();", "3Run")]
        [TestCase("return HotReloadCallerNameOther.PickedInside(\"a\");", "aRun")]
        [TestCase("return AddedNameOf();", "Run")]
        [TestCase("return AddedCaller();", "AddedCaller")]
        [TestCase("return AddedTitle;", "AddedTitle")]
        public async Task Run_NameLeftOutInAMethod_IsTheNameOfTheMethod(string body, string expected)
        {
            await ApplyAsync("Run", "return \"compiled Run\";", body);

            Assert.That(new HotReloadCallerNameHost().Run(), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: a use that leaves the name out means the same overload as in compiled code, also when
        /// another one takes the name as an argument.
        /// </summary>
        [TestCase("return HotReloadCallerNameTargets.PickedOf();", "object Run")]
        [TestCase("return HotReloadCallerNameTargets.ChosenOf();", "optional Run")]
        [TestCase("return HotReloadCallerNameTargets.ChosenOf(number: 1);", "optional Run")]
        [TestCase("return new HotReloadCallerNameChosen().Kind;", "optional Run")]
        [TestCase("HotReloadCallerNameChosen chosen = new(); return chosen.Kind;", "optional Run")]
        [TestCase("return new HotReloadCallerNameChosen()[1];", "optional Run")]
        [TestCase("HotReloadCallerNameChosen chosen = new HotReloadCallerNameChosen(); return chosen?[1];", "optional Run")]
        [TestCase("HotReloadCallerNameChosen chosen = new HotReloadCallerNameChosen(); return chosen?.Call();", "optional Run")]
        [TestCase("return 3.ChosenOn();", "optional Run")]
        [TestCase("int? number = 3; return number?.ChosenOn();", "optional Run")]
        [TestCase("return 3.ChosenInTwo();", "optional Run")]
        [TestCase("return HotReloadCallerNameTargets.EitherOf();", "first Run")]
        [TestCase("int number = 3; return number.OnRef();", "extension")]
        [TestCase("return new { Value = new HotReloadCallerNameChosen() }?.Value.Call();", "optional Run")]
        [TestCase("Func<string> call = () => HotReloadCallerNameOther.ChosenInside(); return call();", "optional Run")]
        public async Task Run_NameLeftOutOfAnOverloadedUse_KeepsTheOverload(string body, string expected)
        {
            await ApplyAsync("Run", "return \"compiled Run\";", body);

            Assert.That(new HotReloadCallerNameHost().Run(), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: an added member gives its own name also when that name means a type, is a keyword, or
        /// belongs to two overloads.
        /// </summary>
        [TestCase("private HotReloadCallerNameMade HotReloadCallerNameMade { get { return HotReloadCallerNameMade.Make(); } }", "return HotReloadCallerNameMade.Name;", "HotReloadCallerNameMade")]
        [TestCase("private string @event() { return NameOf(); }", "return @event();", "event")]
        [TestCase("private string @class => NameOf();", "return @class;", "class")]
        [TestCase("private string Twice() { return NameOf(); } private string Twice(int n) { return n + NameOf(); }", "return Twice() + Twice(1);", "Twice1Twice")]
        [TestCase("private string Both { get { return NameOf(); } set { Said = value + NameOf(); } }", "Both = \"set \"; return Said + Both;", "set BothBoth")]
        public async Task Run_NameLeftOutInAnAddedMember_IsTheNameOfThatMember(string member, string body, string expected)
        {
            await ApplyAsync("Run", "return \"compiled Run\";", body, member + "\n");

            Assert.That(new HotReloadCallerNameHost().Run(), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: an added field or property whose initializer leaves the name out is refused, because
        /// the initializer runs in whichever member reads the value first. The reason says so, and
        /// names the member. One that gives the name is applied, also when it leaves out another
        /// argument, and so is one that leaves it out only in a call that the compiler leaves out.
        /// </summary>
        [TestCase("private string _added = NameOf();", "_added", null)]
        [TestCase("private static string Added = NameOf();", "Added", null)]
        [TestCase("private Func<string> _added = () => NameOf();", "_added()", null)]
        [TestCase("private HotReloadCallerNameMade _added = new HotReloadCallerNameMade { };", "_added.Name", null)]
        [TestCase("private string Added { get; } = NameOf();", "Added", null)]
        [TestCase("private string _added = NameAfter(1, text: \"a\");", "_added", null)]
        [TestCase("private string _added = NameOf(\"given\");", "_added", "given")]
        [TestCase("private string _added = NameAfter(1, name: \"given\");", "_added", "1nonegiven")]
        [TestCase("private string Added { get; } = NameAfter(1, name: \"given\");", "Added", "1nonegiven")]
        [TestCase("private string _added = EitherOf(\"given\", number: 1);", "_added", "first given")]
        [TestCase("private string _added = ChosenOf(number: 1, name: \"given\");", "_added", "optional given")]
        [TestCase("private Func<string> _added = () => { HotReloadConditionalCallUnpassed.Take(NameOf().Length); return \"given\"; };", "_added()", "given")]
        public async Task Run_NameLeftOutInTheInitializerOfAnAddedMember_IsRefused(string member, string use, string expected)
        {
            HotReloadMethodOutcome outcome = await EditAsync(
                "Run",
                "return \"compiled Run\";",
                "return " + use + ";",
                member + "\n");

            if (expected == null)
            {
                Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped));
                Assert.That(outcome.Reason, Does.Contain("'" + use.Split('.', '(')[0] + "'"));
                Assert.That(outcome.Reason, Does.Contain("[CallerMemberName]"));
                return;
            }

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadCallerNameHost().Run(), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: a use that leaves the name out keeps its meaning when the edit renames the parameter.
        /// </summary>
        [TestCase("string NameOf([CallerMemberName] string name = \"\")\n        {\n            return name;", "string NameOf([CallerMemberName] string caller = \"\")\n        {\n            return caller;", "HotReloadCallerNameTargets.NameOf()", "Run")]
        [TestCase("string NameOn(this int item, [CallerMemberName] string name = \"\")\n        {\n            return item + name;", "string NameOn(this int item, [CallerMemberName] string caller = \"\")\n        {\n            return item + caller;", "3.NameOn()", "3Run")]
        [TestCase("HotReloadCallerNameMade([CallerMemberName] string name = \"\")\n        {\n            Name = name;", "HotReloadCallerNameMade([CallerMemberName] string caller = \"\")\n        {\n            Name = caller;", "new HotReloadCallerNameMade().Name", "Run")]
        [TestCase("this[int index, [CallerMemberName] string name = \"\"]\n        {\n            get { return index + name;", "this[int index, [CallerMemberName] string caller = \"\"]\n        {\n            get { return index + caller;", "new HotReloadCallerNameMade()[2]", "2Run")]
        [TestCase("string ChosenOf([CallerMemberName] string name = \"\", int number = 0)\n        {\n            return \"optional \" + name;", "string ChosenOf([CallerMemberName] string caller = \"\", int number = 0)\n        {\n            return \"optional \" + caller;", "HotReloadCallerNameTargets.ChosenOf()", "optional Run")]
        public async Task Run_NameLeftOutForARenamedParameter_IsTheNameOfTheMethod(string compiled, string edited, string use, string expected)
        {
            await ApplyAsync("Run", "return \"compiled Run\";", "return " + use + ";", compiledDeclaration: compiled, editedDeclaration: edited);

            Assert.That(new HotReloadCallerNameHost().Run(), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: a use of a hidden method of a class that the same edit adds gives the name as well.
        /// </summary>
        [Test]
        public async Task Run_NameLeftOutForAHiddenMethodOfAnAddedClass_IsTheNameOfTheMethod()
        {
            const string nextType = "public interface IHotReloadCallerNameRunner<T>\n";
            await ApplyAsync(
                "Run",
                "return \"compiled Run\";",
                "return HotReloadCallerNameAddedClass.Who();",
                compiledDeclaration: nextType,
                editedDeclaration: "public static class HotReloadCallerNameAddedClass\n    {\n"
                    + "        internal static string Who([CallerMemberName] string name = \"\") { return name; }\n    }\n\n    "
                    + nextType);

            Assert.That(new HotReloadCallerNameHost().Run(), Is.EqualTo("Run"));
        }

        /// <summary>
        /// What: the accessors of a property give the name of the property, as the compiler does, and
        /// not the one of the accessor.
        /// </summary>
        [Test]
        public async Task Run_NameLeftOutInAPropertyAccessor_IsTheNameOfTheProperty()
        {
            await ApplyAsync(
                "set_Title",
                "Said = \"compiled set\";",
                "Said = value + HotReloadCallerNameTargets.NameOf();",
                compiledDeclaration: "return \"compiled get\";",
                editedDeclaration: "return \"get \" + HotReloadCallerNameTargets.NameOf();");

            HotReloadCallerNameHost host = new HotReloadCallerNameHost();
            host.Title = "set ";
            Assert.That(host.Said, Is.EqualTo("set Title"));
            Assert.That(host.Title, Is.EqualTo("get Title"));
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
        /// What: an explicit interface implementation gives its name without the interface, also when it
        /// calls a method of that name from a using directive.
        /// </summary>
        [TestCase("NameOf()", "RunExplicitly")]
        [TestCase("RunExplicitly()", "static RunExplicitly")]
        public async Task Run_NameLeftOutInAnExplicitImplementation_IsTheNameInTheInterface(string use, string expected)
        {
            await ApplyAsync("RunExplicitly", "return \"compiled RunExplicitly\";", "return " + use + ";");

            IHotReloadCallerNameRunner<Task<string>> host = new HotReloadCallerNameHost();
            Assert.That(host.RunExplicitly(), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: an explicit interface implementation named like a namespace still reaches the
        /// namespace by that name, which it does not hide in the source: in its own code, in a lambda,
        /// and in the initializer of an added field that it reads.
        /// </summary>
        [TestCase("", "return System.Math.Max(1, 2) + NameOf();")]
        [TestCase("", "return global::System.Math.Max(1, 2) + NameOf();")]
        [TestCase("", "Func<string> run = () => System.Math.Max(1, 2) + NameOf(); return run();")]
        [TestCase("", "string Inner() => System.Math.Max(1, 2) + NameOf(); return Inner();")]
        [TestCase("private int _added = System.Math.Max(1, 2);\n", "return _added + NameOf();")]
        [TestCase("private int[] _added = { System.Math.Max(1, 2) };\n", "return _added[0] + NameOf();")]
        [TestCase("private event Func<int> Added = () => System.Math.Max(1, 2);\n", "return Added() + NameOf();")]
        [TestCase("private System.Collections.Generic.List<System.Int32> _added = new System.Collections.Generic.List<System.Int32>(System.Math.Max(1, 2));\n", "return _added.Capacity + NameOf();")]
        [TestCase("private int Added { get; } = System.Math.Max(1, 2);\n", "return Added + NameOf();")]
        [TestCase("private string _added = nameof(HotReloadGlobalNamespaceHost);\n", "return (_added.Length - 26) + NameOf();")]
        [TestCase("private string _added = $\"{System.Math.Max(1, 2)}\";\n", "return _added + NameOf();")]
        [TestCase("private string Added { get; } = $\"{System.Math.Max(1, 2)}\";\n", "return Added + NameOf();")]
        [TestCase("private string _added = nameof(System.Math);\n", "return (_added.Length - 2) + NameOf();")]
        public async Task Run_NameLeftOutInAnImplementationNamedLikeANamespace_IsApplied(string addedMember, string body)
        {
            await ApplyAsync("System", "return \"compiled System\";", body, addedMember);

            IHotReloadCallerNameRunner<Task<string>> host = new HotReloadCallerNameHost();
            Assert.That(host.System(), Is.EqualTo("2System"));
        }

        /// <summary>
        /// What: an extension method gives its own name, and a call of it written like one of an
        /// instance method keeps its meaning.
        /// </summary>
        [TestCase("NameOn(this int item", "return 3.NameOn();")]
        [TestCase("NameOnRef(this ref int item", "int number = 3; return number.NameOnRef();")]
        [TestCase("NameOnIn(this in int item", "return 3.NameOnIn();")]
        public async Task Run_NameLeftOutInAnExtensionMethod_IsTheNameOfThatMethod(string method, string body)
        {
            string declaration = "string " + method + ", [CallerMemberName] string name = \"\")\n        {\n            return ";
            await ApplyAsync(
                "Run",
                "return \"compiled Run\";",
                body,
                compiledDeclaration: declaration + "item + name;",
                editedDeclaration: declaration + "item + NameOf();");

            Assert.That(new HotReloadCallerNameHost().Run(), Is.EqualTo("3" + method.Substring(0, method.IndexOf('('))));
        }

        /// <summary>
        /// What: an override of a method that every class has gives its own name.
        /// </summary>
        [Test]
        public async Task Run_NameLeftOutInToString_IsToString()
        {
            await ApplyAsync("ToString", "return \"compiled ToString\";", "return NameOf();");

            Assert.That(new HotReloadCallerNameHost().ToString(), Is.EqualTo("ToString"));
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

        private static async Task ApplyAsync(
            string methodName,
            string compiledBody,
            string editedBody,
            string addedMembers = "",
            string compiledDeclaration = MemberAnchor,
            string editedDeclaration = MemberAnchor)
        {
            HotReloadMethodOutcome outcome = await EditAsync(
                methodName,
                compiledBody,
                editedBody,
                addedMembers,
                compiledDeclaration,
                editedDeclaration);
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
        }

        // Edits one body, adds the members that the tests use, and gives the row of the edited one.
        private static async Task<HotReloadMethodOutcome> EditAsync(
            string methodName,
            string compiledBody,
            string editedBody,
            string addedMembers = "",
            string compiledDeclaration = MemberAnchor,
            string editedDeclaration = MemberAnchor)
        {
            string hostPath = Path.GetFullPath(
                Path.Combine(Application.dataPath, "Tests", "Editor", "HotReload", HostFileName));
            string onDisk = File.ReadAllText(hostPath);
            Assert.That(onDisk, Does.Contain(compiledBody), "Precondition: the body must be in the host.");
            Assert.That(onDisk, Does.Contain(MemberAnchor), "Precondition: the members need their place.");
            Assert.That(onDisk, Does.Contain(compiledDeclaration), "Precondition: the declaration must be in the host.");
            string edited = onDisk
                .Replace(compiledBody, editedBody)
                .Replace(compiledDeclaration, editedDeclaration)
                .Replace(
                    MemberAnchor,
                    addedMembers
                    + "        private string AddedNameOf([CallerMemberName] string name = \"\") { return name; }\n\n"
                    + "        private string AddedCaller() { return HotReloadCallerNameTargets.NameOf(); }\n\n"
                    + "        private string AddedTitle { get { return HotReloadCallerNameTargets.NameOf(); } }\n\n"
                    + MemberAnchor);
            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath },
                HotReloadTestSourceWriter.WriteEditedSource("CallerName.cs", edited),
                CancellationToken.None);
            HotReloadMethodOutcome editedRow = result.Methods.FirstOrDefault(row => row.Method.Contains("." + methodName + "("));
            Assert.That(
                editedRow,
                Is.Not.Null,
                "No row for " + methodName + ". " + string.Join(" ", result.Methods.Select(row => row.Method + ": " + row.Reason)));
            return editedRow;
        }
    }
}
