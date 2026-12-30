using System;
using System.Linq;
using System.Threading.Tasks;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Reload on save through the real hot reload, for what depends on both: which scripts can go live
    /// without a refused one, and what a script can use that was saved before it.
    /// </summary>
    public sealed class HotReloadOnSaveE2ETests
    {
        private const string Host = "HotReloadCrossFileAddedMemberHost.cs";
        private const string Caller = "HotReloadCrossFileAddedMemberCaller.cs";
        private const string Holder = "HotReloadCrossFileAddedMemberHolder.cs";
        private const string AddedMethod = "        public int Added(int seed)\n        {\n            return seed + 40;\n        }\n\n";
        private const string AddedField = "        public int Extra = 3;\n\n";
        private const string AddedConst = "        public const int Extra = 3;\n\n";
        private const string TypeThatDoesNotCompile =
            "    public sealed class Shield\n    {\n        public int Block()\n        {\n            return \"no\";\n        }\n    }\n\n";
        private const string BeforeHostType = "    /// <summary>\n    /// Compiled host type";
        private const string BeforeHostMethod = "        public int Value()";
        private const string BeforeHolderProperty = "        public HotReloadCrossFileAddedMemberHost Host";
        private const string ScaledBody = "            return factor;";
        private const string ScaledBodyThatDoesNotCompile = "            return \"no\";";
        private const string CallBody = "            return host.Value();";
        private const string CallAddedBody = "            return host.Added(1);";
        private const string OtherBody = "            return 7;";
        private const string OtherBodyThatReadsTheField = "            return new HotReloadCrossFileAddedMemberHolder().Extra;";
        private const string OtherBodyThatReadsTheConst = "            return HotReloadCrossFileAddedMemberHolder.Extra;";

        private HotReloadOnSaveE2EScope _scope;

        [SetUp]
        public void SetUp()
        {
            _scope = new HotReloadOnSaveE2EScope();
        }

        [TearDown]
        public void TearDown()
        {
            _scope.Dispose();
        }

        /// <summary>
        /// What: a script that was live and is refused now does not keep an edit of another script of its
        /// assembly out of the game, although hot reload would bring a script with live changes along by
        /// itself, and what was live of it stays so.
        /// </summary>
        [Test]
        public async Task Save_WhenALiveScriptIsRefused_BringsAnotherLiveWithoutIt()
        {
            await _scope.SaveAsync((Host, Edit(Host, ScaledBody, "            return factor + 1;")));

            SavedEditsReport report = await _scope.SaveAsync(
                (Host, Edit(Host, BeforeHostType, TypeThatDoesNotCompile + BeforeHostType)),
                (Caller, Edit(Caller, OtherBody, "            return 8;")));

            Assert.That(report.Applied, Is.EqualTo(new[] { PathOf(Caller) }));
            AssertOnlyNotLive(report, Host);
            Assert.That(new HotReloadCrossFileAddedMemberCaller().Other(), Is.EqualTo(8));
            Assert.That(new HotReloadCrossFileAddedMemberHost().Scaled(1), Is.EqualTo(2));
        }

        /// <summary>
        /// What: when no edited method of the assembly can be applied, only the script that holds them is
        /// named, and one that only got a field is brought in without it: another script can use the
        /// field right away.
        /// </summary>
        [TestCase(ScaledBody, ScaledBodyThatDoesNotCompile, "CS0029")]
        [TestCase("public int Gated(int seed)", "public long Gated(int seed)", "return type")]
        public async Task Save_WhenNoEditedMethodCanBeApplied_HoldsNoOtherScriptBack(string text, string replacement, string reason)
        {
            SavedEditsReport refused = await _scope.SaveAsync(
                (Host, Edit(Host, text, replacement)),
                (Holder, Edit(Holder, BeforeHolderProperty, AddedField + BeforeHolderProperty)));

            AssertOnlyNotLive(refused, Host);
            Assert.That(refused.NotLive.Single().Reason, Does.Contain(reason));
            Assert.That(_scope.Host.Reloads.Last(), Is.EqualTo(PathOf(Holder)));
            Assert.That(_scope.Host.LeftOut.Last(), Is.EqualTo(PathOf(Host)));

            SavedEditsReport use = await _scope.SaveAsync((Caller, Edit(Caller, OtherBody, OtherBodyThatReadsTheField)));

            Assert.That(use.Applied, Is.EqualTo(new[] { PathOf(Caller) }));
            AssertOnlyNotLive(use, Host);
            Assert.That(new HotReloadCrossFileAddedMemberCaller().Other(), Is.EqualTo(3));
        }

        /// <summary>
        /// What: a script can use a field or a constant that another one got with an earlier save, when
        /// nobody used it and there was nothing to apply for it.
        /// </summary>
        [TestCase(AddedField, OtherBodyThatReadsTheField)]
        [TestCase(AddedConst, OtherBodyThatReadsTheConst)]
        public async Task Save_WhenItUsesWhatAnEarlierSaveDeclared_GoesLive(string declaration, string use)
        {
            SavedEditsReport declared = await _scope.SaveAsync(
                (Holder, Edit(Holder, BeforeHolderProperty, declaration + BeforeHolderProperty)));
            Assert.That(declared.Applied, Is.Empty, "Precondition: nothing uses the declaration yet.");
            Assert.That(declared.NotLive, Is.Empty);

            SavedEditsReport used = await _scope.SaveAsync((Caller, Edit(Caller, OtherBody, use)));

            Assert.That(used.NotLive, Is.Empty);
            Assert.That(used.Applied, Is.EqualTo(new[] { PathOf(Caller) }));
            Assert.That(new HotReloadCrossFileAddedMemberCaller().Other(), Is.EqualTo(3));
        }

        /// <summary>
        /// What: a script can use a field that was in use before and that nobody uses any more.
        /// </summary>
        [Test]
        public async Task Save_WhenItUsesAFieldThatLostItsOnlyUse_GoesLive()
        {
            await _scope.SaveAsync(
                (Holder, Edit(Holder, BeforeHolderProperty, AddedField + BeforeHolderProperty)),
                (Caller, Edit(Caller, OtherBody, OtherBodyThatReadsTheField)));
            await _scope.SaveAsync((Caller, Edit(Caller, OtherBody, "            return 8;")));

            SavedEditsReport usedAgain = await _scope.SaveAsync(
                (Host, Edit(Host, ScaledBody, "            return factor * new HotReloadCrossFileAddedMemberHolder().Extra;")));

            Assert.That(usedAgain.NotLive, Is.Empty);
            Assert.That(usedAgain.Applied, Is.EqualTo(new[] { PathOf(Host) }));
            Assert.That(new HotReloadCrossFileAddedMemberHost().Scaled(2), Is.EqualTo(6));
        }

        /// <summary>
        /// What: a script that was refused together with the field it uses goes live once it is repaired,
        /// although the script with the field is not saved again.
        /// </summary>
        [Test]
        public async Task Save_WhenTheScriptThatUsesAFieldIsRepaired_GoesLive()
        {
            SavedEditsReport refused = await _scope.SaveAsync(
                (Holder, Edit(Holder, BeforeHolderProperty, AddedField + BeforeHolderProperty)),
                (Caller, Edit(Caller, OtherBody, OtherBodyThatReadsTheField.Replace(";", " + \"no\";"))));
            AssertOnlyNotLive(refused, Caller);

            SavedEditsReport repaired = await _scope.SaveAsync((Caller, Edit(Caller, OtherBody, OtherBodyThatReadsTheField)));

            Assert.That(repaired.NotLive, Is.Empty);
            Assert.That(new HotReloadCrossFileAddedMemberCaller().Other(), Is.EqualTo(3));
        }

        /// <summary>
        /// What: a script that was not touched and calls what a refused script added goes on as it was and
        /// is neither named nor warned about, however the refused one is broken.
        /// </summary>
        [TestCase(ScaledBody, "            return factor")]
        [TestCase(ScaledBody, ScaledBodyThatDoesNotCompile)]
        [TestCase("            return seed + 40;", "            return \"no\";")]
        [TestCase(BeforeHostType, TypeThatDoesNotCompile + BeforeHostType)]
        public async Task Save_WhenAnUntouchedScriptCallsWhatTheRefusedOneAdded_SaysNothingOfIt(string text, string replacement)
        {
            string host = Edit(Host, BeforeHostMethod, AddedMethod + BeforeHostMethod);
            await _scope.SaveAsync((Host, host), (Caller, Edit(Caller, CallBody, CallAddedBody)));

            SavedEditsReport report = await _scope.SaveAsync(
                (Host, Replace(host, text, replacement)),
                (Holder, Edit(Holder, BeforeHolderProperty, AddedField + BeforeHolderProperty)));

            AssertOnlyNotLive(report, Host);
            Assert.That(report.Warnings, Has.None.StartsWith("This run skipped these methods"));
            Assert.That(CallThroughCaller(), Is.EqualTo(41));
        }

        /// <summary>
        /// What: a refused script that calls a method another one added and has changed now goes on calling
        /// the earlier version, which is said, as that other script is live.
        /// </summary>
        [Test]
        public async Task Save_WhenTheRefusedScriptCallsAMethodThatChanged_SaysThatItCallsTheEarlierOne()
        {
            string host = Edit(Host, BeforeHostMethod, AddedMethod + BeforeHostMethod);
            string caller = Edit(Caller, CallBody, CallAddedBody);
            await _scope.SaveAsync((Host, host), (Caller, caller));

            SavedEditsReport refused = await _scope.SaveAsync(
                (Host, Replace(host, "return seed + 40;", "return seed + 70;")),
                (Caller, Replace(caller, OtherBody, "            return \"no\";")));

            Assert.That(refused.Applied, Is.EqualTo(new[] { PathOf(Host) }));
            AssertOnlyNotLive(refused, Caller);
            Assert.That(refused.Warnings.Single(), Does.Contain("Caller.Call(").And.Contain("Host.Added(System.Int32)"));
            Assert.That(CallThroughCaller(), Is.EqualTo(41));

            SavedEditsReport repaired = await _scope.SaveAsync((Caller, caller));

            Assert.That(repaired.NotLive, Is.Empty);
            Assert.That(repaired.Warnings, Is.Empty);
            Assert.That(CallThroughCaller(), Is.EqualTo(71));
        }

        private static void AssertOnlyNotLive(SavedEditsReport report, string fileName)
        {
            Assert.That(report.NotLive.Select(edit => edit.File), Is.EqualTo(new[] { PathOf(fileName) }));
        }

        private static int CallThroughCaller()
        {
            return new HotReloadCrossFileAddedMemberCaller().Call(new HotReloadCrossFileAddedMemberHost());
        }

        private static string PathOf(string fileName)
        {
            return HotReloadOnSaveE2EScope.PathOf(fileName);
        }

        private static string Edit(string fileName, string text, string replacement)
        {
            return Replace(HotReloadOnSaveE2EScope.ReadSource(fileName), text, replacement);
        }

        private static string Replace(string source, string text, string replacement)
        {
            Assert.That(source, Does.Contain(text), "Precondition: the script must hold the text to edit.");
            return source.Replace(text, replacement, StringComparison.Ordinal);
        }
    }
}
