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
    /// Covers members that an edit makes public in the source while the running ones still have the
    /// visibility they were compiled with.
    /// </summary>
    public sealed class HotReloadWidenedMemberTests
    {
        private const string HostFileName = "HotReloadWidenedMemberHost.cs";

        private const string AddedExtension = "        public static int Fresh(this int number) { return number + 1; }\n\n";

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
        /// What: a lambda that uses such a member is refused, with a reason that names the member, and
        /// the same use in the method's own statements is applied.
        /// </summary>
        [TestCase("internal int Field", "public int Field", "Field", 1, "Field")]
        [TestCase("internal static int StaticField", "public static int StaticField", "StaticField", 2, "StaticField")]
        [TestCase("internal int Digits", "public int Digits", "Digits", 4, "Digits")]
        [TestCase("internal int Digits", "public int Digits", "Digits += 2", 6, "Digits")]
        [TestCase("internal int Digits", "public long Digits", "(int)Digits", 4, "Digits")]
        [TestCase("internal int this[", "public long this[", "(int)this[1]", 8, "this[int]")]
        [TestCase("internal set;", "set;", "OnlySetHidden = 3", 3, "OnlySetHidden")]
        [TestCase("internal int this[", "public int this[", "this[1]", 8, "this[int]")]
        [TestCase("internal int Method(int", "public int Method(int", "Method(1)", 9, "Method(int)")]
        [TestCase("internal T Return(T", "public T Return(T", "new HotReloadWidenedMemberBox<int>().Return(15)", 15, "Return(T)")]
        [TestCase("protected int ProtectedMethod", "public int ProtectedMethod", "ProtectedMethod()", 9, "ProtectedMethod()")]
        [TestCase("internal HotReloadWidenedMemberHost(", "public HotReloadWidenedMemberHost(", "new HotReloadWidenedMemberHost(5).FieldValue", 5, "HotReloadWidenedMemberHost(int)")]
        [TestCase("internal static class", "public static class", "HotReloadWidenedMemberHiddenClass.Method()", 12, "HotReloadWidenedMemberHiddenClass")]
        [TestCase("internal static class", "public static class", "HotReloadWidenedMemberHiddenClass.ExtensionMethod(this)", 13, "HotReloadWidenedMemberHiddenClass")]
        [TestCase("internal static class", "public static class", "this.ExtensionMethod()", 13, "HotReloadWidenedMemberHiddenClass")]
        [TestCase("internal delegate int", "public delegate int", "Call()", 24, "HotReloadWidenedMemberCall")]
        [TestCase("internal delegate int", "public delegate int", "Call.Invoke()", 24, "HotReloadWidenedMemberCall")]
        [TestCase("internal sealed class", "public sealed class", "Items[0].Number", 20, "HotReloadWidenedMemberItem")]
        [TestCase("internal sealed class", "public sealed class", "Items.First().Number", 20, "HotReloadWidenedMemberItem")]
        [TestCase("internal sealed class", "public sealed class", "-Amount", 41, "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "Amount * 2", 84, "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "Amount ? 46 : 0", 46, "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "((string)Amount).Length + 47", 49, "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "Math.Sign(Math.Max(Amount, 1L)) + 48", 49, "HotReloadWidenedMemberAmount")]
        public async Task Run_MemberMadePublic_IsRefusedOnlyInALambda(
            string compiled,
            string edited,
            string use,
            int expected,
            string named)
        {
            HotReloadMethodOutcome lambda = await RunEditedAsync("Run", compiled, edited, "return -1;", "Func<int> run = () => " + use + "; return run();");
            AssertRefused(lambda, named);

            HotReloadMethodOutcome statement = await RunEditedAsync("Run", compiled, edited, "return -1;", "return " + use + ";");
            Assert.That(statement.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), statement.Reason);
            Assert.That(new HotReloadWidenedMemberHost().Run(), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: a lambda that uses such a member only in a call that the compiler leaves out is applied.
        /// </summary>
        [Test]
        public async Task Run_MemberMadePublicInACallThatIsLeftOut_IsApplied()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "Run",
                "internal int Method(int",
                "public int Method(int",
                "return -1;",
                "Func<int> run = () => { HotReloadConditionalCallUnpassed.Take(Method(1)); return 9; }; return run();");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadWidenedMemberHost().Run(), Is.EqualTo(9));
        }

        /// <summary>
        /// What: a subscription to such an event is refused in a lambda, also when the event belongs to
        /// a generic class, and applied in the method's own statements.
        /// </summary>
        [TestCase("internal event Action<int> Changed", "public event Action<int> Changed", "HotReloadWidenedMemberHost item = new HotReloadWidenedMemberHost();", "Changed")]
        [TestCase("internal event Action<T> Filled", "public event Action<T> Filled", "HotReloadWidenedMemberBox<int> item = new HotReloadWidenedMemberBox<int>();", "Filled")]
        public async Task Run_EventMadePublic_IsRefusedOnlyInALambda(string compiled, string edited, string item, string named)
        {
            HotReloadMethodOutcome lambda = await RunEditedAsync(
                "Run",
                compiled,
                edited,
                "return -1;",
                item + " Action run = () => item." + named + " += value => { }; run(); return item.HandlerCount;");
            AssertRefused(lambda, named);

            HotReloadMethodOutcome statement = await RunEditedAsync(
                "Run",
                compiled,
                edited,
                "return -1;",
                item + " item." + named + " += value => { }; return item.HandlerCount + 20;");
            Assert.That(statement.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), statement.Reason);
            Assert.That(new HotReloadWidenedMemberHost().Run(), Is.EqualTo(21));
        }

        /// <summary>
        /// What: a call that only the compiler writes counts as a use.
        /// </summary>
        [TestCase("internal void Deconstruct", "public void Deconstruct", "(int first, int second) = this; return first + second;", "Deconstruct(out int, out int)")]
        [TestCase("internal IEnumerator<int> GetEnumerator", "public IEnumerator<int> GetEnumerator", "int sum = 0; foreach (int item in this) { sum += item; } return sum;", "GetEnumerator()")]
        [TestCase("internal set { Last", "set { Last", "HotReloadWidenedMemberTail tail = new HotReloadWidenedMemberTail(); tail[^1] = 5; return tail.Last;", "this[int]")]
        [TestCase("internal set { Last", "set { Last", "HotReloadWidenedMemberTail tail = new HotReloadWidenedMemberTail(); int rest; (tail[^1], rest) = (5, 6); return tail.Last + rest;", "this[int]")]
        [TestCase("internal set { Last", "set { Last", "return new HotReloadWidenedMemberTail { [0] = 5 }.Last;", "this[int]")]
        [TestCase("internal int Length", "public int Length", "return new HotReloadWidenedMemberHiddenLength()[^1];", "Length")]
        [TestCase("internal get; set; } = new", "get; set; } = new", "return new HotReloadWidenedMemberHost { Filled = { 1 } }.RunValue;", "Filled")]
        [TestCase("internal sealed class", "public sealed class", "int sum = 1; sum += Amount; return sum;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "var amount = Amount; amount++; return 1;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "var amount = Amount; ++amount; return 1;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "long number = Amount; return (int)number;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "while (Amount) { return 1; } return 2;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "foreach (long number in new[] { Amount }) { return (int)number; } return 0;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "foreach ((long number, int rest) in new[] { (Amount, 1) }) { return (int)number + rest; } return 0;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "foreach ((long, int) pair in new[] { (Amount, 1) }) { return pair.Item2; } return 0;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "var pair = (Amount, 1); (long number, int rest) = pair; return (int)number + rest;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "var pair = ((Amount, 1), 2); ((long number, int rest), int last) = pair; return (int)number + rest + last;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "var pair = (Amount, 1); (long, int) numbers = pair; return numbers.Item2;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "var amount = Amount; return (int)(amount ?? 0L);", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "var pair = (Amount, 1); return pair == (1L, 1) ? 1 : 2;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "var pair = ((Amount, 1), 2); return pair == ((1L, 1), 2) ? 1 : 2;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "(long number, int rest) = new KeyValuePair<HotReloadWidenedMemberAmount, int>(Amount, 1); return (int)number + rest;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "var pair = ((Amount, 1), 2); (long, int) numbers; int rest; (numbers, rest) = pair; return numbers.Item2 + rest;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "(long, int) numbers; int rest; (numbers, rest) = new KeyValuePair<(HotReloadWidenedMemberAmount, int), int>((Amount, 1), 2); return numbers.Item2 + rest;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "(long, int) numbers; int rest; (numbers, rest) = new HotReloadWidenedMemberBox<HotReloadWidenedMemberAmount>(); return numbers.Item2 + rest;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "foreach (((long, int) numbers, int rest) in new[] { ((Amount, 1), 2) }) { return rest; } return 0;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "(long number, string text) = (Amount, null); return text == null ? (int)number : 0;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal sealed class", "public sealed class", "foreach (((long, int) numbers, int rest) in new[] { new KeyValuePair<(HotReloadWidenedMemberAmount, int), int>((Amount, 1), 2) }) { return rest; } return 0;", "HotReloadWidenedMemberAmount")]
        [TestCase("internal struct", "public struct", "var step = default(HotReloadWidenedMemberStep); step++; return 1;", "HotReloadWidenedMemberStep")]
        [TestCase("internal struct", "public struct", "var step = default(HotReloadWidenedMemberStep); step += 1; return 1;", "HotReloadWidenedMemberStep")]
        [TestCase("internal struct", "public struct", "HotReloadWidenedMemberStep? step = default(HotReloadWidenedMemberStep); step++; return 1;", "HotReloadWidenedMemberStep")]
        [TestCase("internal struct", "public struct", "var pair = (default(HotReloadWidenedMemberStep), 1); return pair == (54, 1) ? 1 : 2;", "HotReloadWidenedMemberStep")]
        [TestCase("internal int Select", "public int Select", "return from n in Source select n;", "Select(System.Func<int, int>)")]
        [TestCase("internal int SelectMany", "public int SelectMany", "return from n in Source from m in new[] { n } select n + m;", "SelectMany(System.Func<int, int[]>, System.Func<int, int, int>)")]
        [TestCase("internal IEnumerable<T> Cast", "public IEnumerable<T> Cast", "return (from int n in Castable select n).First();", "Cast<T>()")]
        [TestCase("internal IEnumerable<T> Cast", "public IEnumerable<T> Cast", "return (from n in new[] { 1, 2, 3 } join int m in Castable on n equals m select m).First();", "Cast<T>()")]
        public async Task Run_MethodMadePublicCalledByTheCompiler_IsRefusedInALambda(string compiled, string edited, string statements, string named)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "Run",
                compiled,
                edited,
                "return -1;",
                "Func<int> run = () => { " + statements + " }; return run();");

            AssertRefused(outcome, named);
        }

        /// <summary>
        /// What: a lambda may not call an operator or a conversion of a class that is not public either,
        /// also where no operator stands in the source. The method itself may.
        /// </summary>
        [TestCase("return -amount;", "Uses an operator or a conversion of")]
        [TestCase("long number = amount; return (int)number;", "Uses an operator or a conversion of")]
        [TestCase("while (amount) { return 1; } return 2;", "Uses an operator or a conversion of")]
        [TestCase("int sum = 1; sum += amount; return sum;", "Uses an operator or a conversion of")]
        [TestCase("return (int)(amount ?? 0L);", "Uses an operator or a conversion of")]
        [TestCase("foreach (long number in new[] { amount }) { return (int)number; } return 0;", "Lambda, local-function, or query-expression bodies")]
        [TestCase("return (equal, 1) == (equal, 1) ? 1 : 0;", "Uses an operator or a conversion of")]
        [TestCase("return ((equal, 1), 2) == ((equal, 1), 2) ? 1 : 0;", "Uses an operator or a conversion of")]
        [TestCase("return (1, 1) == (equal, 1) ? 1 : 0;", "Uses an operator or a conversion of")]
        [TestCase("return (equal, 1) == (1, 1) ? 1 : 0;", "Uses an operator or a conversion of")]
        [TestCase("return (derived, 1) != (derived, 1) ? 0 : 1;", "Uses an operator or a conversion of")]
        public async Task Run_OperatorOfAHiddenClassInALambda_IsRefused(string statements, string reason)
        {
            string locals = "var amount = Amount; var equal = new HotReloadWidenedMemberEqual(); var derived = new HotReloadWidenedMemberDerivedEqual(); ";
            HotReloadMethodOutcome lambda = await RunEditedAsync(
                "Run",
                "internal sealed class",
                "internal sealed class",
                "return -1;",
                locals + "Func<int> run = () => { " + statements + " }; return run();");
            Assert.That(lambda.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), lambda.Reason);
            Assert.That(lambda.Reason, Does.StartWith(reason));

            HotReloadMethodOutcome statement = await RunEditedAsync(
                "Run",
                "internal sealed class",
                "internal sealed class",
                "return -1;",
                locals + statements);
            Assert.That(statement.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), statement.Reason);
            Assert.That(new HotReloadWidenedMemberHost().Run(), Is.Positive);
        }

        /// <summary>
        /// What: a lambda may not take a value apart through a hidden method, also where an overload that
        /// the code cannot reach would give the value another type.
        /// </summary>
        [Test]
        public async Task Run_ValueOfAnotherAssemblyTakenApartByAHiddenMethodInALambda_IsRefused()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "Run",
                "return -1;",
                "return -1;",
                "return -1;",
                "return Array.ConvertAll(ShimReferenceForeignInternal.ForeignHiddenPickParts.Get(1), part => { (int first, int second) = part; return first + second; })[0];");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.StartWith("Lambda, local-function, or query-expression bodies"));
        }

        /// <summary>
        /// What: the method itself evaluates the first source of its query and those of its joins, which
        /// may use what is hidden from the lambdas.
        /// </summary>
        [TestCase("var amount = Amount; return (from n in new[] { -amount } select n).First();", 41)]
        [TestCase("var amount = Amount; return (from n in new[] { 1 } join m in new[] { amount * 0 + 1 } on n equals m select m + 1).First();", 2)]
        [TestCase("return (from n in new[] { HotReloadWidenedMemberHiddenClass.ExtensionOfNumber(1) } select n + _unchanged).First();", 21)]
        public async Task Run_QueryReadsAHiddenSource_IsApplied(string statements, int expected)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "Run",
                "internal sealed class",
                "internal sealed class",
                "return -1;",
                statements);

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadWidenedMemberHost().Run(), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: a type given in a later from clause converts inside a lambda, and one in the first from
        /// clause or in a join does not.
        /// </summary>
        [TestCase("(from n in new[] { 1 } from int m in Castable select m).First()", false)]
        [TestCase("(from int n in Castable select n).First()", true)]
        [TestCase("(from n in new[] { 53 } join int m in Castable on n equals m select m).First()", true)]
        public async Task Run_QueryConvertsWithAMethodMadePublic_IsRefusedOnlyInItsLambdas(string query, bool applies)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "Run",
                "internal IEnumerable<T> Cast",
                "public IEnumerable<T> Cast",
                "return -1;",
                "return " + query + ";");
            if (!applies)
            {
                AssertRefused(outcome, "Cast<T>()");
                return;
            }

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadWidenedMemberHost().Run(), Is.EqualTo(53));
        }

        /// <summary>
        /// What: all of an async body, of an added method, of a getter that needs an accessor, and of a
        /// body that raises an event runs outside the member's assembly, so a use in their own statements is refused as well.
        /// </summary>
        [TestCase("RunAsync", "public Task<int> RunAsync()\n        {\n            return Task.FromResult(-3);", "public async Task<int> RunAsync()\n        {\n            await Task.Yield(); return Field;")]
        [TestCase("Added", "        public int Run()\n", "        public int Added() { return Field; }\n\n        public int Run()\n")]
        [TestCase("get_RunValue", "return -2;", "Func<int> run = () => _unchanged; return run() + Field;")]
        [TestCase("Run", "return -1;", "Unwatched?.Invoke(); return Field;")]
        public async Task Run_BodyOutsideTheAssemblyUsesAMemberMadePublic_IsRefused(string method, string compiledBody, string editedBody)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(method, "internal int Field", "public int Field", compiledBody, editedBody);

            AssertRefused(outcome, "Field");
        }

        /// <summary>
        /// What: a lambda is not refused for a constant, whose value the compiler writes into the body,
        /// for a name, for reading through the accessor that was public before, for another overload,
        /// for a member that is still private, for an event that it reads, for an extension method of a
        /// type from elsewhere, which an accessor stands for, for a member that this edit adds or gives
        /// another type, which runs in the patch, for an initializer that fills nothing, or for a type
        /// that it only names.
        /// </summary>
        [TestCase("internal const int Constant", "public const int Constant", "Constant", 3)]
        [TestCase("internal int Field", "public int Field", "nameof(Field).Length", 5)]
        [TestCase("internal set;", "set;", "OnlySetHidden", 5)]
        [TestCase("internal int Method(int", "public int Method(int", "Method(\"ab\")", 2)]
        [TestCase("internal int Field", "public int Field", "_unchanged", 6)]
        [TestCase("internal event Action<int> Changed", "public event Action<int> Changed", "Changed == null ? 7 : 8", 7)]
        [TestCase("internal static class", "public static class", "3.ExtensionOfNumber()", 17)]
        [TestCase("internal sealed class", "public sealed class", "Items.Count", 1)]
        [TestCase("internal sealed class", "public sealed class", "typeof(HotReloadWidenedMemberItem).Name.Length", 26)]
        [TestCase("internal sealed class", "public sealed class", "((object)Items[0]) is HotReloadWidenedMemberItem ? 26 : 0", 26)]
        [TestCase("internal sealed class", "public sealed class", "((HotReloadWidenedMemberItem)(object)Items[0]) == null ? 0 : 28", 28)]
        [TestCase("internal sealed class", "public sealed class", "new HotReloadWidenedMemberItem[3].Length", 3)]
        [TestCase("internal sealed class", "public sealed class", "new List<HotReloadWidenedMemberItem>().Count + 30", 30)]
        [TestCase("internal sealed class", "public sealed class", "((Func<HotReloadWidenedMemberItem, int>)(given => 32))(null)", 32)]
        [TestCase("internal delegate int", "public delegate int", "((Delegate)(HotReloadWidenedMemberCall)(() => 34)) == null ? 0 : 33", 33)]
        [TestCase("internal enum", "public enum", "Choice == HotReloadWidenedMemberChoice.Some ? 36 : 0", 36)]
        [TestCase("internal int Method(int", "public long Method(int", "(int)Method(1)", 9)]
        [TestCase("internal int Field", "public int Field", "((Func<int>)(() => { var (one, two) = new KeyValuePair<int, int>(30, 8); return one + two; }))()", 38)]
        [TestCase("internal sealed class", "public sealed class", "(default(HotReloadWidenedMemberToken), 1) == (default(HotReloadWidenedMemberToken), 1) ? 56 : 0", 56)]
        [TestCase("internal sealed class", "public sealed class", "(new HotReloadWidenedMemberMatch<HotReloadWidenedMemberToken>(), 1) == (default(HotReloadWidenedMemberToken), 1) ? 57 : 0", 57)]
        [TestCase("internal get; set; } = new", "get; set; } = new", "new HotReloadWidenedMemberHost { Filled = { } }.RunValue", -2)]
        [TestCase("internal static class HotReloadWidenedMemberHiddenClass\n    {\n", "public static class HotReloadWidenedMemberHiddenClass\n    {\n" + AddedExtension, "3.Fresh()", 4)]
        [TestCase("internal static class HotReloadWidenedMemberHiddenClass\n    {\n", "public static class HotReloadWidenedMemberHiddenClass\n    {\n" + AddedExtension, "HotReloadWidenedMemberHiddenClass.Fresh(3)", 4)]
        public async Task Run_LambdaBesideAMemberMadePublic_IsApplied(string compiled, string edited, string use, int expected)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync("Run", compiled, edited, "return -1;", "Func<int> run = () => " + use + "; return run();");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadWidenedMemberHost().Run(), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: a local function is not taken for the member of the same name.
        /// </summary>
        [Test]
        public async Task Run_LambdaCallsALocalFunctionNamedLikeAHiddenMember_IsApplied()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "Run",
                "private static int Same()",
                "private static int Same()",
                "return -1;",
                "static int Same() => 22; Func<int> run = () => Same(); return run();");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadWidenedMemberHost().Run(), Is.EqualTo(22));
        }

        /// <summary>
        /// What: of a query, only what runs in its lambdas is refused. The method itself evaluates the
        /// first source and the sources of its joins.
        /// </summary>
        [TestCase("(from n in new[] { Field } select n + 1).First()", 2)]
        [TestCase("(from n in new[] { 1 } join m in new[] { Field } on n equals m select m + 2).First()", 3)]
        [TestCase("(from n in new[] { 1 } select n into k join m in new[] { Field } on k equals m select m + 3).First()", 4)]
        [TestCase("(from n in new[] { 1 } select n + Field).First()", null)]
        [TestCase("(from n in new[] { 1 } from m in new[] { Field } select m).First()", null)]
        [TestCase("(from n in new[] { 1 } join m in new[] { 1 } on n equals Field select m).First()", null)]
        [TestCase("(from n in new[] { 1 } join m in new[] { 1 } on Field equals m select m).First()", null)]
        [TestCase("(from n in new[] { 1 } let m = Field select m).First()", null)]
        [TestCase("(from n in new[] { 1 } where n == Field select n).First()", null)]
        [TestCase("(from n in new[] { 1 } orderby Field select n).First()", null)]
        [TestCase("(from n in new[] { 1 } select n into k select k + Field).First()", null)]
        [TestCase("(from n in new[] { 1 } group Field by n).First().First()", null)]
        [TestCase("(from n in new[] { 1 } group n by Field).First().First()", null)]
        [TestCase("(from n in new[] { 1 }.Select(k => k + Field) select n).First()", null)]
        [TestCase("new[] { 1 }.Select(k => (from n in new[] { Field } select n).First()).First()", null)]
        [TestCase("((Func<IEnumerable<int>>)(() => from n in new[] { Field } select n))().First()", null)]
        [TestCase("((Func<IEnumerable<int>>)(() => { return from n in new[] { Field } select n; }))().First()", null)]
        [TestCase("(from n in new[] { 1 } from m in (from k in new[] { Field } select k) select m).First()", null)]
        public async Task Run_QueryUsesAMemberMadePublic_IsRefusedOnlyInItsLambdas(string query, int? expected)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync("Run", "internal int Field", "public int Field", "return -1;", "return " + query + ";");
            if (expected == null)
            {
                AssertRefused(outcome, "Field");
                return;
            }

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadWidenedMemberHost().Run(), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: the method itself calls the operators of its query, and only the lambdas that they
        /// take run elsewhere.
        /// </summary>
        [TestCase("from n in Source select n + 50", 51)]
        [TestCase("from n in Source from m in new[] { n } select n + m", 2)]
        [TestCase("(from n in new[] { from k in Source select k + 51 } select n).First()", 52)]
        public async Task Run_QueryCallsAnOperatorMadePublic_IsApplied(string query, int expected)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync("Run", "internal int Select", "public int Select", "return -1;", "return " + query + ";");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadWidenedMemberHost().Run(), Is.EqualTo(expected));
        }

        /// <summary>
        /// What: a query that would call a method that this edit adds is skipped, and does not call the
        /// one that the added method hides.
        /// </summary>
        [Test]
        public async Task Run_QueryCallsAnAddedHiddenMethod_IsRefused()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "Run",
                "internal int Method(int",
                "private new int Select(Func<int, int> selector) { return selector(57); }\n\n        internal int Method(int",
                "return -1;",
                "return from n in this select n;");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
        }

        /// <summary>
        /// What: a getter whose lambda reads an event that this edit adds needs no accessor, so its own
        /// statements may use the member.
        /// </summary>
        [Test]
        public async Task Run_GetterWhoseLambdaReadsAnAddedEvent_IsApplied()
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "get_RunValue",
                "internal int Field",
                "private event Action Added;\n\n        public int Field",
                "return -2;",
                "Func<int> run = () => Added == null ? 22 : 0; return run() + Field;");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadWidenedMemberHost().RunValue, Is.EqualTo(23));
        }

        /// <summary>
        /// What: an added field does not start with the value of such a member, nor with one whose
        /// getter is hidden, because its initializer runs in the patch.
        /// </summary>
        [TestCase("internal static int StaticField", "public static int StaticField", "int _seed = HotReloadWidenedMemberHost.StaticField")]
        [TestCase("internal static int StaticField", "public static int StaticField", "IEnumerable<int> _seed = from n in new[] { HotReloadWidenedMemberHost.StaticField } select n")]
        [TestCase("internal get; set; } = 17", "get; set; } = 17", "int _seed = HotReloadWidenedMemberHost.ReadHidden")]
        [TestCase("internal get; set; } = 17", "internal get; set; } = 17", "int _seed = HotReloadWidenedMemberHost.ReadHidden")]
        [TestCase("internal sealed class", "public sealed class", "long _seed = default(HotReloadWidenedMemberAmount)")]
        [TestCase("internal sealed class", "internal sealed class", "long _seed = default(HotReloadWidenedMemberAmount)")]
        [TestCase("internal int Select", "internal int Select", "int _seed = from n in new HotReloadWidenedMemberSource() select n")]
        [TestCase("internal void Deconstruct", "internal void Deconstruct", "Func<int> _seed = () => { (int first, int second) = new HotReloadWidenedMemberHost(); return first; }")]
        public async Task Run_AddedFieldStartsWithAMemberOutOfReach_IsRefused(string compiled, string edited, string field)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "get_Length",
                compiled,
                edited,
                "public int Length => 1;",
                "private " + field + ";\n\n        public int Length => _seed == null ? 0 : 1;");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain("_seed"));
        }

        /// <summary>
        /// What: an added field may start with the type object of a class that is not public, which no
        /// runtime check stands before.
        /// </summary>
        [TestCase("internal sealed class")]
        [TestCase("public sealed class")]
        public async Task Run_AddedFieldStartsWithAHiddenTypeObject_IsApplied(string edited)
        {
            HotReloadMethodOutcome outcome = await RunEditedAsync(
                "Run",
                "internal sealed class",
                edited,
                "        public int Run()\n        {\n            return -1;",
                "        private Type _seed = typeof(HotReloadWidenedMemberItem);\n\n        public int Run()\n        {\n            return _seed.Name.Length;");

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Patched), outcome.Reason);
            Assert.That(new HotReloadWidenedMemberHost().Run(), Is.EqualTo(26));
        }

        private static void AssertRefused(HotReloadMethodOutcome outcome, string named)
        {
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadMethodOutcomeKind.Skipped), outcome.Reason);
            Assert.That(outcome.Reason, Does.Contain(named + "'"));
            Assert.That(outcome.Reason, Does.Contain("this edit makes visible to other assemblies"));
        }

        // Changes one declaration and one body of the host.
        private static async Task<HotReloadMethodOutcome> RunEditedAsync(
            string methodName,
            string compiledDeclaration,
            string editedDeclaration,
            string compiledBody,
            string editedBody)
        {
            string hostPath = Path.GetFullPath(
                Path.Combine(Application.dataPath, "Tests", "Editor", "HotReload", HostFileName));
            string onDisk = File.ReadAllText(hostPath);
            Assert.That(onDisk, Does.Contain(compiledDeclaration), "Precondition: the declaration must be in the host.");
            Assert.That(onDisk, Does.Contain(compiledBody), "Precondition: the body must be in the host.");
            string edited = onDisk.Replace(compiledBody, editedBody).Replace(compiledDeclaration, editedDeclaration);
            HotReloadOrchestratorResult result = await HotReloadCompositionRoot.Services.Orchestrator.RunAsync(
                new[] { hostPath },
                HotReloadTestSourceWriter.WriteEditedSource("WidenedMember.cs", edited),
                CancellationToken.None);
            foreach (HotReloadMethodOutcome outcome in result.Methods)
            {
                if (outcome.Method.Contains("." + methodName + "("))
                {
                    return outcome;
                }
            }

            throw new AssertionException("No row for " + methodName + ". " + string.Join(" ", result.Methods.Select(row => row.Method + ": " + row.Reason)));
        }
    }
}
