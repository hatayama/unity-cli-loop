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
    /// Edits of a class whose code takes a value from a class in a file that the reload is not given. The
    /// member that the patch calls on such a value must be the one that the edited source means.
    /// </summary>
    public sealed class HotReloadValueOfAnotherFileTests
    {
        private const string HostFileName = "HotReloadCompilerCalledHost.cs";
        private const string AddedAdd = "public new void Add(int number) { Sum += number * 10; }";
        private const string AddedParts = "public new void Deconstruct(out int first, out int second) { first = 10; second = 20; }";
        private const string AddedPickOfABase = "public int Pick(HotReloadCompilerCalledBase other) { return 2; }";
        private const string AddedAddOfItself = "public void Add(HotReloadCompilerCalledHost other) { Sum = 2; }";
        private const string Owner = "HotReloadCompilerCalledOwner owner = new HotReloadCompilerCalledOwner(); ";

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
        /// What: a use that would reach a member of the last compile instead of the one that the edit adds
        /// is refused, whether the source names the member or the compiler does.
        /// </summary>
        [TestCase("return new HotReloadCompilerCalledOwner { Host = { 5 } }.Host.Sum;", AddedAdd, "Add(int)")]
        [TestCase("System.Func<int> run = () => new HotReloadCompilerCalledOwner { Host = { 5 } }.Host.Sum; return run();", AddedAdd, "Add(int)")]
        [TestCase("(int first, int second) = new HotReloadCompilerCalledOwner().Host; return first + second;", AddedParts, "Deconstruct(out int, out int)")]
        [TestCase("foreach (int number in new HotReloadCompilerCalledOwner().Host) { return number; } return 0;", "public new IEnumerator<int> GetEnumerator() { yield return 30; }", "GetEnumerator()")]
        [TestCase("return new HotReloadCompilerCalledOwner().Host[^1];", "public new int Length => 60;", "Length")]
        [TestCase("return new HotReloadCompilerCalledOwner().Host.Length;", "public new int Length => 60;", "Length")]
        [TestCase(Owner + "owner.Host.Add(5); return owner.Host.Sum;", AddedAdd, "Add(int)")]
        [TestCase(Owner + "owner?.Host?.Add(5); return owner.Host.Sum;", AddedAdd, "Add(int)")]
        [TestCase(Owner + "System.Action<int> add = owner.Host.Add; add(5); return owner.Host.Sum;", AddedAdd, "Add(int)")]
        [TestCase(Owner + "return owner.Host.Pick(owner.Host);", "public int Pick(HotReloadCompilerCalledHost other) { return 2; }", "Pick(HotReloadCompilerCalledHost)")]
        [TestCase("return Pick(new HotReloadCompilerCalledOwner().Host);", "public int Pick(HotReloadCompilerCalledHost other) { return 2; }", "Pick(HotReloadCompilerCalledHost)")]
        [TestCase("return new[] { new HotReloadCompilerCalledOwner() } is { Length: 1 } owners && owners[0] is { Host: (10, 20) } ? 1 : 0;", AddedParts, "Deconstruct(out int, out int)")]
        [TestCase(Owner + "return owner.Host is { Mark: 80 } ? 1 : 0;", "public new int Mark = 80;", "Mark")]
        [TestCase(Owner + "return owner is { Host: { Mark: 80 } } ? 1 : 0;", "public new int Mark = 80;", "Mark")]
        [TestCase(Owner + "return owner.Host.Read();", "public new Func<int> Read => () => 2;", "Read")]
        [TestCase(Owner + "return owner.Host is (10, 20) ? 1 : 0;", AddedParts, "Deconstruct(out int, out int)")]
        [TestCase(Owner + "return from number in owner.Host select number + 1;", "public new int Select(Func<int, int> selector) { return selector(40); }", "Select(System.Func<int, int>)")]
        [TestCase("((int first, int second), int third) = new HotReloadCompilerCalledOwner().Pair; return first + second;", AddedParts, "Deconstruct(out int, out int)")]
        [TestCase("(int first, int second, int third) = new HotReloadCompilerCalledOwner().Host; return first;", "public void Deconstruct(out int first, out int second, out int third) { first = second = third = 9; }", "Deconstruct(out int, out int, out int)")]
        [TestCase("foreach ((int first, int second) in new HotReloadCompilerCalledOwner().Several) { return first + second; } return 0;", AddedParts, "Deconstruct(out int, out int)")]
        [TestCase("foreach ((int first, int second) in new HotReloadCompilerCalledOwner().Listed) { return first + second; } return 0;", AddedParts, "Deconstruct(out int, out int)")]
        [TestCase("foreach ((int first, int second) in new HotReloadCompilerCalledOwner().Walk) { return first + second; } return 0;", AddedParts, "Deconstruct(out int, out int)")]
        [TestCase(Owner + "return from number in owner.Host where number > 1 select number;", "public HotReloadCompilerCalledBase Where(Func<int, bool> test) { return null; }", "Where(System.Func<int, bool>)")]
        [TestCase(Owner + "return owner.Host.Take(() => owner.Host);", "public int Take(Func<HotReloadCompilerCalledHost> make) { return 2; }", "Take(System.Func<HotReloadCompilerCalledHost>)")]
        [TestCase(Owner + "return owner.Host.Pick(other: owner.Internally);", AddedPickOfABase, "Pick(HotReloadCompilerCalledBase)")]
        [TestCase(Owner + "return owner.Host.Pick(owner.Internally);", AddedPickOfABase, "Pick(HotReloadCompilerCalledBase)")]
        [TestCase(Owner + "owner.Host.Give(out var value); return value == null ? 1 : 2;", "public void Give(out int value) { value = 2; }", "Give(out int)")]
        [TestCase(Owner + "return owner.Host[5];", "public new int this[int index] => 50;", "this[int]")]
        [TestCase(Owner + "owner.Host.Add(number: 5); return owner.Host.Sum;", AddedAdd, "Add(int)")]
        [TestCase("new HotReloadCompilerCalledOwner { Host = { Mark = 80 } }; return 1;", "public new int Mark = 7;", "Mark")]
        [TestCase("return new HotReloadCompilerCalledHost { new HotReloadCompilerCalledOwner().Host }.Sum;", AddedAddOfItself, "Add(HotReloadCompilerCalledHost)")]
        public async Task Run_AddedMemberHidesAnother_IsRefused(string statements, string added, string named)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(statements, added);

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason.Replace("io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload.", string.Empty), Does.Contain("." + named + "' with a value from code that this reload was not given"));
        }

        /// <summary>
        /// What: an extension method that the edit adds counts as well, where it takes the class of the value
        /// or an array of it.
        /// </summary>
        [TestCase("return new HotReloadCompilerCalledOwner().Host.Label();", "HotReloadCompilerCalledHost")]
        [TestCase("return new[] { new HotReloadCompilerCalledOwner().Host }.Label();", "HotReloadCompilerCalledHost[]")]
        public async Task Run_AddedExtensionMethodFitsBetter_IsRefused(string statements, string taken)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(statements, "private int _unrelated;", AddedExtensionMethod(taken));

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain("Label("));
        }

        /// <summary>
        /// What: such a method counts as well where the compiler calls it, for an array of the class, and where
        /// the value is an argument.
        /// </summary>
        [TestCase("(int first, int second) = new HotReloadCompilerCalledOwner().Several; return first + second;", "void Deconstruct(this HotReloadCompilerCalledHost[] values, out int first, out int second) { first = second = 2; }", "Deconstruct(")]
        [TestCase("return 5.Tie(new HotReloadCompilerCalledOwner().Host);", "int Tie(this object value, HotReloadCompilerCalledHost other) { return 2; }", "Tie(")]
        public async Task Run_AddedExtensionMethodWouldBeCalled_IsRefused(string statements, string method, string named)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                statements, "private int _unrelated;", AddedToTheExtensions("public static " + method));

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain(named));
        }

        /// <summary>
        /// What: such a method is called where the edit adds its class too, which takes the value.
        /// </summary>
        [Test]
        public async Task Run_AddedClassHasAnExtensionMethodThatFitsBetter_IsApplied()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "return new HotReloadCompilerCalledOwner().Host.Label();",
                "private int _unrelated;",
                AddedClass("public static int Label(this HotReloadCompilerCalledHost value) { return 2; }", "static "));

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadCompilerCalledHost().Run(), Is.EqualTo(2));
        }

        /// <summary>
        /// What: an extension method that the edit adds does not count where the other one fits the value
        /// better.
        /// </summary>
        [TestCase("return new HotReloadCompilerCalledOwner().Host.Label();", "object value")]
        [TestCase("return new[] { new HotReloadCompilerCalledOwner().Host }.Label();", "object value")]
        [TestCase("return new HotReloadCompilerCalledOwner().Host.Label();", "object value, int number = 0")]
        public async Task Run_AddedExtensionMethodFitsWorse_IsApplied(string statements, string parameters)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                statements,
                "private int _unrelated;",
                AddedToTheExtensions("public static int Label(this " + parameters + ") { return 2; }"));

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadCompilerCalledHost().Run(), Is.EqualTo(1));
        }

        /// <summary>
        /// What: a member that the edit adds to a record counts where 'with' names it.
        /// </summary>
        [Test]
        public async Task Run_AddedMemberOfARecordHidesAnother_IsRefused()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                Owner + "return (owner.Record with { Mark = 9 }).ReadMark();",
                "private int _unrelated;",
                ("        public const int Nothing = 0;\n", "        public const int Nothing = 0;\n\n        public new int Mark;\n"));

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain("HotReloadCompilerCalledRecordHeir.Mark' with a value"));
        }

        /// <summary>
        /// What: a method that the edit adds counts where the value has the other one from an interface alone.
        /// </summary>
        [Test]
        public async Task Run_AddedMethodComesBeforeTheOneOfAnInterface_IsRefused()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "foreach (int number in new HotReloadCompilerCalledOwner().List) { return number; } return 0;",
                "private int _unrelated;",
                ("        IEnumerator<int> IEnumerable<int>.GetEnumerator()\n", "        public IEnumerator<int> GetEnumerator() { yield return 30; }\n\n        IEnumerator<int> IEnumerable<int>.GetEnumerator()\n"));

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain("HotReloadCompilerCalledList.GetEnumerator()' with a value"));
        }

        /// <summary>
        /// What: a class that the edit adds is not introduced where code of it that hot reload cannot patch,
        /// such as the value of a field, would use another member in place of an added one: on a value of the
        /// edited class, through the compiler or by name, and on a value from another file.
        /// </summary>
        [TestCase("nameof(HotReloadCompilerCalledHost.Current.Length).Length", "public new static string Current => string.Empty;", "HotReloadCompilerCalledHost.Current")]
        [TestCase("0; static HotReloadCompilerCalledFresh() => HotReloadCompilerCalledHost.Log(++Value)", "[System.Diagnostics.Conditional(\"ULOOP_COMPILER_CALLED_TEST\")] public static void Log(int number) { }", "HotReloadCompilerCalledHost.Log(int)")]
        [TestCase("new HotReloadCompilerCalledHost()[^1]", "public new int Length => 90;", "HotReloadCompilerCalledHost.Length")]
        [TestCase("new HotReloadCompilerCalledHost().Mark", "public new int Mark = 80;", "HotReloadCompilerCalledHost.Mark")]
        [TestCase("new HotReloadCompilerCalledOwner().Host.Mark", "public new int Mark = 80;", "HotReloadCompilerCalledHost.Mark")]
        [TestCase("new HotReloadCompilerCalledHost().Label()", "public int Label() { return 2; }", "HotReloadCompilerCalledHost.Label()")]
        public async Task Run_FieldOfAnAddedClassUsesAnAddedMember_IsRefused(string value, string member, string named)
        {
            HotReloadOrchestratorResult result = await ApplyEditedAsync(
                "return 9;", member, AddedClass("public static int Value = " + value + ";"));

            Assert.That(
                result.Warnings,
                Has.Some.Contains("HotReloadCompilerCalledFresh uses the added member").And.Some.Contains(named + "' outside the body"));
            Assert.That(result.IntroducedTypes, Is.Empty);
            Assert.That(new HotReloadCompilerCalledHost().Run(), Is.EqualTo(9));
        }

        /// <summary>
        /// What: so is one that would use an extension method in place of an added method, also where only its
        /// assembly may use that one and only the class of the value fits it.
        /// </summary>
        [Test]
        public async Task Run_FieldOfAnAddedClassWouldUseAnExtensionMethod_IsRefused()
        {
            HotReloadOrchestratorResult result = await ApplyEditedAsync(
                "return 9;",
                "private int _unrelated;",
                AddedClass("public static int Value = new HotReloadCompilerCalledHost().Tag();"),
                ("        public int Length => 6;\n", "        public int Tag() { return 2; }\n\n        public int Length => 6;\n"));

            Assert.That(result.Warnings, Has.Some.Contains("HotReloadCompilerCalledBase.Tag()' outside the body"));
            Assert.That(result.IntroducedTypes, Is.Empty);
        }

        /// <summary>
        /// What: so is one that would use another extension method in place of an added one.
        /// </summary>
        [Test]
        public async Task Run_FieldOfAnAddedClassUsesAnAddedExtensionMethod_IsRefused()
        {
            HotReloadOrchestratorResult result = await ApplyEditedAsync(
                "return 9;",
                "private int _unrelated;",
                AddedClass("public static int Value = new[] { new HotReloadCompilerCalledHost() }.Tally();"),
                AddedToTheExtensions("public static int Tally(this HotReloadCompilerCalledHost[] values) { return 2; }"));

            Assert.That(result.Warnings, Has.Some.Contains("HotReloadCompilerCalledHostExtensions.Tally("));
            Assert.That(result.IntroducedTypes, Is.Empty);
        }

        /// <summary>
        /// What: such a class is introduced where that code only takes the name of the added member.
        /// </summary>
        [Test]
        public async Task Run_FieldOfAnAddedClassNamesAnAddedMember_IsApplied()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "return HotReloadCompilerCalledFresh.Value;",
                "public new int Mark = 80;",
                AddedClass("public static int Value = nameof(HotReloadCompilerCalledHost.Mark).Length;"));

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadCompilerCalledHost().Run(), Is.EqualTo(4));
        }

        /// <summary>
        /// What: a class that the edit adds is held to the same rule.
        /// </summary>
        [Test]
        public async Task Run_AddedClassUsesSuchAValue_IsRefused()
        {
            HotReloadOrchestratorResult result = await ApplyEditedAsync(
                "return HotReloadCompilerCalledFresh.Read();",
                AddedParts,
                AddedClass("public static int Read() { (int first, int second) = new HotReloadCompilerCalledOwner().Host; return first + second; }"));

            HotReloadMethodOutcome outcome = result.Methods.Single(method => method.Method.Contains(".Read("));
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain("Deconstruct(out int, out int)' with a value"));
        }

        /// <summary>
        /// What: such a use is refused in a method that the edit adds, in a getter, and in the initializer
        /// of an added field.
        /// </summary>
        [TestCase("return Added();", AddedAdd + " private int Added() { " + Owner + "owner.Host.Add(5); return owner.Host.Sum; }", ".Added(", "Add(int)' with a value")]
        [TestCase("return Value;", AddedAdd, ".get_Value(", "Add(int)' with a value")]
        [TestCase("return _added();", AddedParts + " private Func<int> _added = () => { (int first, int second) = HotReloadCompilerCalledFactory.Make(); return first + second; };", ".Run(", "'_added'")]
        public async Task Run_AddedMemberHidesAnotherInAnotherKindOfCode_IsRefused(string statements, string added, string row, string reason)
        {
            HotReloadOrchestratorResult result = await ApplyEditedAsync(
                statements, added, ("get { return -1; }", "get { " + Owner + "owner.Host.Add(5); return owner.Host.Sum; }"));

            HotReloadMethodOutcome outcome = result.Methods.Single(method => method.Method.Contains(row));
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain(reason));
        }

        /// <summary>
        /// What: a use that means the same member with and without the edit is applied, and so is the form
        /// that the refusal tells to write.
        /// </summary>
        [TestCase("HotReloadCompilerCalledHost host = new HotReloadCompilerCalledOwner().Host; host.Add(5); return host.Sum;", AddedAdd, 50)]
        [TestCase(Owner + "owner.Host.Add(5); return owner.Host.Sum;", "public void Add(string text) { Sum = 9; }", 5)]
        [TestCase("(int first, int second) = new HotReloadCompilerCalledOwner().Host; return first + second;", "public int Unrelated() { return 9; }", 3)]
        [TestCase("return HotReloadCompilerCalledInternally.Part.Number;", "private int _unrelated;", 8)]
        [TestCase("return new HotReloadCompilerCalledOwner { Host = { 5 } }.Host.Sum;", "public void Add(string text) { Sum = 9; }", 5)]
        [TestCase("return new List<object> { new HotReloadCompilerCalledOwner().Host }.Count;", AddedAdd, 1)]
        [TestCase(Owner + "Action<int> add = owner.Host.Add; add(5); return owner.Host.Sum;", "public void Add(string text) { Sum = 9; }", 5)]
        [TestCase(Owner + "Action<int> add = owner.Host.Add; add(5); return owner.Host.Sum;", "public void Add(int number, int times) { Sum = 9; }", 5)]
        [TestCase(Owner + "return owner.Host[\"four\"]();", "private int _unrelated;", 4)]
        [TestCase("return _added();", "private Func<int> _added = () => { (int first, int second) = HotReloadCompilerCalledFactory.Make(); return first + second; };", 3)]
        [TestCase("return _added();", AddedParts + " private Func<int> _added = () => { HotReloadCompilerCalledFactory.Check(HotReloadCompilerCalledFactory.Make() is (10, 20)); return 9; };", 9)]
        [TestCase("return nameof(HotReloadCompilerCalledOwner.Host.Length).Length;", "public new int Length => 60;", 6)]
        [TestCase("HotReloadCompilerCalledHost.Trace(new HotReloadCompilerCalledOwner { Host = { 5 } }); return 9;", AddedAdd, 9)]
        [TestCase(Owner + "owner.Host.Add(number: 5); return owner.Host.Sum;", "public void Add(string text) { Sum = 9; }", 5)]
        [TestCase(Owner + "owner.Host.Add(number: 5); return owner.Host.Sum;", "public new void Add(int amount) { Sum = 9; }", 5)]
        [TestCase(Owner + "return owner.Host.Pick(owner.Host);", "public int Pick(string text) { return 2; }", 1)]
        [TestCase("return RunAsync() == null ? 0 : 9;", "public Task<int> RunAsync(int number = 0) { return null; }", 9)]
        [TestCase("(int first, int second) = new HotReloadCompilerCalledOwner().Host; return first + second;", "public void Deconstruct(out int first, out int second, out int third) { first = second = third = 9; }", 3)]
        [TestCase(Owner + "(string key, int value) = new KeyValuePair<string, int>(\"key\", 4); return value + owner.Host.Sum;", AddedParts, 4)]
        [TestCase(Owner + "return owner.Host.Sum + (owner.Privately is { Mark: 8 } ? 1 : 0);", "public new int Mark = 80;", 1)]
        [TestCase("return Inspect(new HotReloadCompilerCalledOwner().Host);", "public int Inspect(object value) { return 7; }", 7)]
        public async Task Run_AddedMemberHidesNone_IsApplied(string statements, string added, int expected)
        {
            await AssertAppliedAsync(statements, added, expected);
        }

        /// <summary>
        /// What: a member that the edit adds to a base class does not count where the class of the value
        /// has its own.
        /// </summary>
        [Test]
        public async Task Run_AddedMemberIsHiddenItself_IsApplied()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "return new HotReloadCompilerCalledOwner().Internally.Own();",
                "private int _unrelated;",
                ("        public int Length => 6;\n", "        public int Own() { return 70; }\n\n        public int Length => 6;\n"));

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadCompilerCalledHost().Run(), Is.EqualTo(7));
        }

        /// <summary>
        /// What: a member that the edit adds to a base class counts where the value has a class of another
        /// file that derives from it.
        /// </summary>
        [Test]
        public async Task Run_AddedMemberOfABaseHidesAnother_IsRefused()
        {
            (string, string) addedToTheBase = ("        public int Length => 6;\n", "        public new int GetHashCode() { return 70; }\n\n        public int Length => 6;\n");
            HotReloadMethodOutcome refused = await RunEditedAsync(
                "return new HotReloadCompilerCalledOwner().Internally.GetHashCode();", "private int _unrelated;", addedToTheBase);

            Assert.That(refused.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), refused.Reason);
            Assert.That(refused.Reason, Does.Contain(".GetHashCode()' with a value from code that this reload was not given"));

            HotReloadMethodOutcome advised = await RunEditedAsync(
                "HotReloadCompilerCalledBase host = new HotReloadCompilerCalledOwner().Internally; return host.GetHashCode();", "private int _unrelated;", addedToTheBase);

            Assert.That(advised.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), advised.Reason);
            Assert.That(new HotReloadCompilerCalledHost().Run(), Is.EqualTo(70));
        }

        /// <summary>
        /// What: a method that only its assembly may call runs where the patched method itself makes the
        /// call.
        /// </summary>
        [TestCase("return new HotReloadCompilerCalledOwner { Internally = { 5 } }.Internally.Sum;", 50)]
        [TestCase("(int first, int second) = new HotReloadCompilerCalledOwner().Internally; return first + second;", 30)]
        [TestCase(Owner + "owner.Internally.Add(5); return owner.Internally.Sum;", 50)]
        [TestCase("return new HotReloadCompilerCalledOwner().Internally.Mark;", 80)]
        [TestCase("return new HotReloadCompilerCalledOwner().Internally.Length;", 60)]
        [TestCase("return HotReloadCompilerCalledInternally.Kind();", 2)]
        [TestCase("System.Func<string> run = () => nameof(HotReloadCompilerCalledOwner.Internally.Mark); return run().Length;", 4)]
        [TestCase("Action run = () => Trace(new HotReloadCompilerCalledOwner().Internally.Mark); run(); return 9;", 9)]
        [TestCase("Trace(new HotReloadCompilerCalledOwner { Privately = { 5 } }); return 9;", 9)]
        public async Task Run_InternalMemberInTheOwnStatements_IsApplied(string statements, int expected)
        {
            await AssertAppliedAsync(statements, "private int _unrelated;", expected);
        }

        /// <summary>
        /// What: such a call is refused in code that runs apart from the patched method.
        /// </summary>
        [TestCase("System.Func<int> run = () => new HotReloadCompilerCalledOwner { Internally = { 5 } }.Internally.Sum; return run();", "Add")]
        [TestCase("System.Func<int> run = () => { (int first, int second) = new HotReloadCompilerCalledOwner().Internally; return first + second; }; return run();", "Deconstruct")]
        [TestCase("System.Func<int> run = () => { " + Owner + "owner.Internally.Add(5); return owner.Internally.Sum; }; return run();", "Add")]
        [TestCase("System.Func<int> run = () => new HotReloadCompilerCalledOwner().Internally.Mark; return run();", "Mark")]
        [TestCase("System.Func<int> run = () => new HotReloadCompilerCalledOwner().Internally.Length; return run();", "Length")]
        [TestCase("System.Func<int> run = () => HotReloadCompilerCalledInternally.Kind(); return run();", "Kind")]
        public async Task Run_InternalMemberInALambda_IsRefused(string statements, string named)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(statements, "private int _unrelated;");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.StartWith("'" + named + "' is internal to 'HotReloadCompilerCalledInternally'"));
        }

        /// <summary>
        /// What: an inherited member is applied where the patch uses the one that the source means: a protected
        /// one in a lambda, where an accessor stands for it, and an internal one in the own statements.
        /// </summary>
        [TestCase("System.Func<int> run = () => Kept(); return run();", 90)]
        [TestCase("return Veiled();", 2)]
        [TestCase("return HotReloadCompilerCalledVeil.Kind();", 2)]
        [TestCase("Log(); return 9;", 9)]
        [TestCase("foreach ((int first, int second) in new[] { this }) { return first + second; } return 0;", 7)]
        [TestCase("((int first, int second), int third) = (this, 1); return first + second + third;", 8)]
        [TestCase("return new[] { this } is { Length: 1 } all && all[0] is (3, 4) ? 1 : 0;", 1)]
        public async Task Run_InheritedMember_IsApplied(string statements, int expected)
        {
            HotReloadMethodOutcome outcome = await RunInheritorAsync("return -2;", statements, ".Inherit(");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadCompilerCalledHeir().Inherit(), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: an inherited internal member is refused where the patch would call the one that it hides: a
        /// protected one in a lambda, and a static one by its bare name.
        /// </summary>
        [TestCase("System.Func<int> run = () => Veiled(); return run();", "'Veiled' is internal to 'HotReloadCompilerCalledVeil'")]
        [TestCase("return Kind();", "'Kind' is internal to 'HotReloadCompilerCalledVeil'")]
        public async Task Run_InheritedInternalMemberHidesAnother_IsRefused(string statements, string reason)
        {
            HotReloadMethodOutcome outcome = await RunInheritorAsync("return -2;", statements, ".Inherit(");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.StartWith(reason));
        }

        /// <summary>
        /// What: a collection is filled where the methods that it keeps to itself fit the element worse or not
        /// at all, and where the code may call the better match.
        /// </summary>
        [TestCase("return new HotReloadCompilerCalledBag { 5 }.Value;", 4)]
        [TestCase("return new HotReloadCompilerCalledShelf { this }.Value;", 2)]
        public async Task Run_CollectionKeepsNoBetterMatchToItself_IsApplied(string statements, int expected)
        {
            await AssertAppliedAsync(statements, "private int _unrelated;", expected);
        }

        /// <summary>
        /// What: a collection initializer is refused where the patch would call a better match that the code
        /// cannot reach: a private one that takes an edited class, also where the class of the collection
        /// inherits the other one, and a protected one of a base class on a value of that class.
        /// </summary>
        [TestCase("return -1;", "return new HotReloadCompilerCalledBag { this }.Value;", "Host.Run(", "Bag")]
        [TestCase("return -2;", "return new HotReloadCompilerCalledBox { this }.Value;", ".Inherit(", "Box")]
        [TestCase("return -3;", "return new HotReloadCompilerCalledBag { \"text\" }.Value;", ".Fill(", "Bag")]
        public async Task Run_CollectionKeepsABetterMatchToItself_IsRefused(string compiled, string statements, string row, string owner)
        {
            HotReloadMethodOutcome outcome = await RunInheritorAsync(compiled, statements, row);

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain("HotReloadCompilerCalled" + owner + ".Add("));
        }

        /// <summary>
        /// What: code is refused where the patch would call a protected method for a value that the code may not
        /// call it on, although it may for another value beside it.
        /// </summary>
        [TestCase("((int first, int second), (int third, int fourth)) = (this, new HotReloadCompilerCalledKeeper()); return third;", "Deconstruct")]
        [TestCase("return (this, new HotReloadCompilerCalledKeeper()) is (_, (1, 2)) ? 1 : 0;", "Deconstruct")]
        [TestCase("foreach ((int first, int second) in HotReloadCompilerCalledFactory.Around(this)) { return first; } return 0;", "Deconstruct")]
        [TestCase("return new HotReloadCompilerCalledKeeper { this }.Filled;", "Add")]
        public async Task Run_ProtectedMethodWorksOnOneOfTwoValues_IsRefused(string statements, string named)
        {
            HotReloadMethodOutcome outcome = await RunInheritorAsync("return -2;", statements, ".Inherit(");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain("HotReloadCompilerCalledKeeper." + named + "("));
        }

        /// <summary>
        /// What: a loop is refused where the patch would walk through a class with a method that is not public,
        /// which Unity's compiler passes over for the one of the interface.
        /// </summary>
        [TestCase("foreach (int number in this) { return number; } return 0;", "HotReloadCompilerCalledKeeper.GetEnumerator()")]
        [TestCase("System.Func<int> run = () => { foreach (int number in this) { return number; } return 0; }; return run();", "HotReloadCompilerCalledKeeper.GetEnumerator()")]
        [TestCase("System.Func<Task<int>> run = async () => { await foreach (int number in new HotReloadCompilerCalledStream()) { return number; } return 0; }; return run().Result;", "HotReloadCompilerCalledStream.GetAsyncEnumerator(")]
        public async Task Run_LoopWouldUseAMethodThatIsNotPublic_IsRefused(string statements, string named)
        {
            Assert.That(new HotReloadCompilerCalledKeeper().FirstOfItself(), Is.EqualTo(1), "Precondition: the interface is used.");

            HotReloadMethodOutcome outcome = await RunInheritorAsync("return -2;", statements, ".Inherit(");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.StartWith("The patch could use").And.Contain(named));
        }

        /// <summary>
        /// What: a loop is applied where the method that is not public takes an argument, or belongs to another
        /// assembly, which the patch leaves as it is.
        /// </summary>
        [TestCase("foreach (object item in new HotReloadCompilerCalledBox()) { return 1; } return 9;")]
        [TestCase("foreach (object item in new ShimReferenceForeignInternal.ForeignHiddenPickSequence()) { return 1; } return 9;")]
        public async Task Run_LoopCannotUseTheMethodThatIsNotPublic_IsApplied(string statements)
        {
            await AssertAppliedAsync(statements, "private int _unrelated;", 9);
        }

        /// <summary>
        /// What: a method that the edit adds, and a field that starts with such a call, are refused.
        /// </summary>
        [TestCase("return Added();", "private int Added() { return HotReloadCompilerCalledInternally.Kind(); }", ".Added(", "'Kind' is internal to 'HotReloadCompilerCalledInternally'")]
        [TestCase("return _added;", "private int _added = HotReloadCompilerCalledInternally.Kind();", ".Run(", "'_added'")]
        public async Task Run_InternalMemberInAnAddedMember_IsRefused(string statements, string added, string row, string reason)
        {
            HotReloadOrchestratorResult result = await ApplyEditedAsync(statements, added);

            HotReloadMethodOutcome outcome = result.Methods.Single(method => method.Method.Contains(row));
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain(reason));
        }

        /// <summary>
        /// What: a use that the compiler takes past a private method, which the patch would call, is refused.
        /// </summary>
        [TestCase("return new HotReloadCompilerCalledOwner { Privately = { 5 } }.Privately.Sum;")]
        [TestCase("(int first, int second) = new HotReloadCompilerCalledOwner().Privately; return first + second;")]
        [TestCase(Owner + "owner.Privately.Add(5); return owner.Privately.Sum;")]
        public async Task Run_PrivateMemberHidesAnother_IsRefused(string statements)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(statements, "private int _unrelated;");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain("HotReloadCompilerCalledPrivately"));
        }

        // The edit that adds a class with the members to the file.
        private static (string Compiled, string Edited) AddedClass(string members, string modifier = "")
        {
            const string next = "    /// <summary>\n    /// The class that the tests edit.";
            return (next, "    public " + modifier + "class HotReloadCompilerCalledFresh\n    {\n        " + members + "\n    }\n\n" + next);
        }

        // The edit that adds the extension method 'Label' for the type to a class of the file.
        private static (string Compiled, string Edited) AddedExtensionMethod(string taken)
        {
            return AddedToTheExtensions("public static int Label(this " + taken + " value) { return 2; }");
        }

        private static (string Compiled, string Edited) AddedToTheExtensions(string method)
        {
            const string before = "        public const int Unrelated = 0;\n";
            return (before, before + "\n        " + method + "\n");
        }

        private static async Task<HotReloadMethodOutcome> RunInheritorAsync(string compiled, string statements, string row)
        {
            string path = PathOfTheHost();
            string source = File.ReadAllText(path);
            int start = source.IndexOf(compiled, System.StringComparison.Ordinal);
            Assert.That(start, Is.GreaterThan(0), "Precondition: the code must be in the file.");
            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { path },
                HotReloadTestSourceWriter.WriteEditedSource(HostFileName, source.Remove(start, compiled.Length).Insert(start, statements)),
                CancellationToken.None);
            return result.Methods.Single(method => method.Method.Contains(row));
        }

        private static string PathOfTheHost()
        {
            return Path.GetFullPath(Path.Combine(Application.dataPath, "Tests", "Editor", "HotReload", HostFileName));
        }

        private static async Task AssertAppliedAsync(string statements, string added, int expected)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(statements, added);

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadCompilerCalledHost().Run(), Is.EqualTo(expected));
        }

        private static async Task<HotReloadMethodOutcome> RunEditedAsync(
            string statements,
            string added,
            params (string Compiled, string Edited)[] edits)
        {
            HotReloadOrchestratorResult result = await ApplyEditedAsync(statements, added, edits);
            return result.Methods.Single(row => row.Method.Contains(".Run("));
        }

        private static async Task<HotReloadOrchestratorResult> ApplyEditedAsync(
            string statements,
            string added,
            params (string Compiled, string Edited)[] edits)
        {
            string path = PathOfTheHost();
            string edited = File.ReadAllText(path);
            foreach ((string compiledText, string editedText) in edits
                .Append(("public int Run()\n        {\n            return -1;", "public int Run()\n        {\n            " + statements))
                .Append(("        public int Value\n", "        " + added + "\n\n        public int Value\n")))
            {
                Assert.That(edited, Does.Contain(compiledText), "Precondition: the code must be in the file.");
                edited = edited.Replace(compiledText, editedText);
            }

            return await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { path },
                HotReloadTestSourceWriter.WriteEditedSource(HostFileName, edited),
                CancellationToken.None);
        }
    }
}
