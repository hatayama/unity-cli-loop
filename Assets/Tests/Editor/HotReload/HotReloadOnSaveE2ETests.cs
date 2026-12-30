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
        // Why it is not on disk: Unity would compile it, and then its type were not new.
        private const string NewScript = "UncompiledOnSavePlate.cs";
        private const string AddedMethod = "        public int Added(int seed)\n        {\n            return seed + 40;\n        }\n\n";
        private const string AddedField = "        public int Extra = 3;\n\n";
        private const string AddedConst = "        public const int Extra = 3;\n\n";
        private const string NewType =
            "    public sealed class Plate\n    {\n        public int Block()\n        {\n            return 5;\n        }\n    }\n\n";
        private const string TypeThatDoesNotCompile =
            "    public sealed class Shield\n    {\n        public int Block()\n        {\n            return \"no\";\n        }\n    }\n\n";
        private const string BeforeHostType = "    /// <summary>\n    /// Compiled host type";
        private const string BeforeCallerType = "    /// <summary>\n    /// Compiled caller type";
        private const string BeforeHostMethod = "        public int Value()";
        private const string BeforeHolderType = "    /// Compiled holder type";
        private const string BeforeHolderProperty = "        public HotReloadCrossFileAddedMemberHost Host";
        private const string ScaledBody = "            return factor;";
        private const string ScaledBodyThatDoesNotCompile = "            return \"no\";";
        private const string CallBody = "            return host.Value();";
        private const string CallAddedBody = "            return host.Added(1);";
        private const string OtherBody = "            return 7;";
        private const string OtherBodyThatReadsTheField = "            return new HotReloadCrossFileAddedMemberHolder().Extra;";
        private const string EarlierBody = "What runs is still the body an earlier reload applied.";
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
        /// nobody used it and there was nothing to apply for it. That save has nothing to warn about.
        /// </summary>
        [TestCase(AddedField, OtherBodyThatReadsTheField)]
        [TestCase(AddedConst, OtherBodyThatReadsTheConst)]
        public async Task Save_WhenItUsesWhatAnEarlierSaveDeclared_GoesLive(string declaration, string use)
        {
            SavedEditsReport declared = await _scope.SaveAsync(
                (Holder, Edit(Holder, BeforeHolderProperty, declaration + BeforeHolderProperty)));
            Assert.That(declared.Applied, Is.Empty, "Precondition: nothing uses the declaration yet.");
            Assert.That(declared.NotLive, Is.Empty);
            Assert.That(declared.Warnings, Is.Empty);

            SavedEditsReport used = await _scope.SaveAsync((Caller, Edit(Caller, OtherBody, use)));

            Assert.That(used.NotLive, Is.Empty);
            Assert.That(used.Applied, Is.EqualTo(new[] { PathOf(Caller) }));
            Assert.That(new HotReloadCrossFileAddedMemberCaller().Other(), Is.EqualTo(3));
        }

        /// <summary>
        /// What: that also holds when something of the script with the constant went live, but nothing hot
        /// reload keeps a record of its content for: a new type, saved before the constant or with it, or
        /// a method that was taken back. An unrelated save in between changes nothing about it.
        /// </summary>
        [TestCase("type; type, constant")]
        [TestCase("type, constant")]
        [TestCase("method; constant")]
        public async Task Save_WhenItUsesWhatAScriptWithoutARecordDeclared_GoesLive(string earlierSaves)
        {
            foreach (string earlierSave in earlierSaves.Split(';'))
            {
                SavedEditsReport earlier = await _scope.SaveAsync((Host, WriteHost(earlierSave)));
                Assert.That(earlier.NotLive, Is.Empty, "Precondition: the earlier saves are live.");
            }

            await _scope.SaveAsync((Holder, Edit(Holder, BeforeHolderProperty, AddedField + BeforeHolderProperty)));

            SavedEditsReport used = await _scope.SaveAsync(
                (Caller, Edit(Caller, OtherBody, "            return HotReloadCrossFileAddedMemberHost.Extra;")));

            Assert.That(used.NotLive, Is.Empty);
            Assert.That(used.Applied, Is.EqualTo(new[] { PathOf(Caller) }));
            Assert.That(new HotReloadCrossFileAddedMemberCaller().Other(), Is.EqualTo(3));
        }

        /// <summary>
        /// What: that also holds for a script Unity has never compiled, whose type got the constant or the
        /// field with a later save than the first one. That there is no compiled version of the script to
        /// compare it with is to be expected and not said with any of the saves.
        /// </summary>
        [TestCase(AddedConst, "            return UncompiledOnSavePlate.Extra;")]
        [TestCase(AddedField, "            return new UncompiledOnSavePlate().Extra;")]
        public async Task Save_WhenItUsesWhatANewScriptGotLater_GoesLive(string added, string usingBody)
        {
            await _scope.SaveAsync((NewScript, WriteNewScript(string.Empty)));
            SavedEditsReport gotLater = await _scope.SaveAsync((NewScript, WriteNewScript(added)));
            SavedEditsReport unrelated = await _scope.SaveAsync((Host, Edit(Host, ScaledBody, "            return factor + 1;")));

            SavedEditsReport used = await _scope.SaveAsync((Caller, Edit(Caller, OtherBody, usingBody)));

            Assert.That(used.NotLive, Is.Empty);
            Assert.That(used.Applied, Is.EqualTo(new[] { PathOf(Caller) }));
            Assert.That(new HotReloadCrossFileAddedMemberCaller().Other(), Is.EqualTo(3));
            Assert.That(gotLater.Warnings, Is.Empty);
            Assert.That(unrelated.Warnings, Is.Empty);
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
        /// What: a script that was live, breaks and is repaired goes live again, however it was broken and
        /// however often it was saved so: the script with the field it uses is not forgotten while hot
        /// reload refuses both, whether something else of that one is live or not.
        /// </summary>
        [TestCase(OtherBody, "            return \"no\";", false)]
        [TestCase(OtherBody, "            return \"no\";", true)]
        [TestCase(OtherBody, "            return 7", false)]
        [TestCase(BeforeCallerType, TypeThatDoesNotCompile + BeforeCallerType, false)]
        public async Task Save_WhenALiveScriptBreaksAndIsRepaired_StillFindsTheFieldItUses(
            string text,
            string brokenText,
            bool isThereANewType)
        {
            string holder = Edit(Holder, BeforeHolderProperty, AddedField + BeforeHolderProperty);
            holder = isThereANewType ? Replace(holder, BeforeHolderType, NewType + BeforeHolderType) : holder;
            await _scope.SaveAsync((Holder, holder), (Caller, Edit(Caller, OtherBody, OtherBodyThatReadsTheField)));
            for (int save = 0; save < 3; save++)
            {
                SavedEditsReport broken = await _scope.SaveAsync(
                    (Caller, Edit(Caller, text, brokenText) + "// Saved again: " + save + "\n"));
                AssertOnlyNotLive(broken, Caller);
            }

            SavedEditsReport repaired = await _scope.SaveAsync(
                (Caller, Edit(Caller, OtherBody, OtherBodyThatReadsTheField.Replace(";", " + 4;"))));

            Assert.That(repaired.NotLive, Is.Empty);
            Assert.That(repaired.Applied, Is.EqualTo(new[] { PathOf(Caller) }));
            Assert.That(new HotReloadCrossFileAddedMemberCaller().Other(), Is.EqualTo(7));
        }

        /// <summary>
        /// What: when a save takes away a field that a script nobody touched uses, that script goes on with
        /// the body it had, and the answer says so with the compiler's reason, also beside another script
        /// that is not live for a reason of its own.
        /// </summary>
        [TestCase(ScaledBody, ScaledBody)]
        [TestCase(ScaledBody, ScaledBodyThatDoesNotCompile)]
        [TestCase(ScaledBody, "            return factor")]
        [TestCase("        private int _stored;", "        private int _stored = 5;")]
        public async Task Save_WhenItTakesAwayWhatAnUntouchedScriptUses_SaysWhatGoesOnWithTheEarlierBody(string text, string replacement)
        {
            await _scope.SaveAsync(
                (Holder, Edit(Holder, BeforeHolderProperty, AddedField + BeforeHolderProperty)),
                (Caller, Edit(Caller, OtherBody, OtherBodyThatReadsTheField)));

            SavedEditsReport report = await _scope.SaveAsync(
                (Holder, Edit(Holder, BeforeHolderProperty, AddedField.Replace("Extra", "Renamed") + BeforeHolderProperty)),
                (Host, Edit(Host, text, replacement)));

            string onCaller = report.Warnings.Single(warning => warning.Contains("Caller.Other()"));
            Assert.That(onCaller, Does.Contain("Caller.Other(): " + EarlierBody).And.Contain("(CS1061: ").And.Contain("'Extra'"));
            Assert.That(new HotReloadCrossFileAddedMemberCaller().Other(), Is.EqualTo(3));
        }

        /// <summary>
        /// What: a script that is taken back in the same save as one that is refused counts as live, although
        /// the reload that took its change off is the refused one and the next finds nothing to take off.
        /// </summary>
        [Test]
        public async Task TakeBack_WhenAScriptSavedWithItIsRefused_SaysThatItIsLive()
        {
            await _scope.SaveAsync((Caller, Edit(Caller, OtherBody, "            return 8;")));

            SavedEditsReport report = await _scope.TakeBackAsync(
                Caller,
                (Host, Edit(Host, ScaledBody, ScaledBodyThatDoesNotCompile)));

            Assert.That(report.Applied, Is.EqualTo(new[] { PathOf(Caller) }));
            AssertOnlyNotLive(report, Host);
            Assert.That(new HotReloadCrossFileAddedMemberCaller().Other(), Is.EqualTo(7));
        }

        /// <summary>
        /// What: nothing is said of a script whose edit is taken back after it was refused, since the running
        /// code never had it.
        /// </summary>
        [Test]
        public async Task TakeBack_WhenTheEditWasRefused_SaysNothing()
        {
            SavedEditsReport refused = await _scope.SaveAsync((Caller, Edit(Caller, OtherBody, "            return \"no\";")));
            AssertOnlyNotLive(refused, Caller);

            SavedEditsReport takenBack = await _scope.TakeBackAsync(Caller);

            Assert.That(takenBack.Applied, Is.Empty);
            Assert.That(takenBack.NotLive, Is.Empty);
            Assert.That(takenBack.Warnings, Is.Empty);
        }

        /// <summary>
        /// What: a script that is taken back counts as live after the next reload when the one that took its
        /// change off was refused as a whole, because another script was saved again meanwhile.
        /// </summary>
        [Test]
        public async Task TakeBack_WhenAnotherScriptIsSavedAgainDuringTheReload_SaysThatItIsLive()
        {
            await _scope.SaveAsync((Caller, Edit(Caller, OtherBody, "            return 8;")));

            _scope.SaveBeforeNextCommit(Host, Edit(Host, ScaledBody, "            return factor + 3;"));
            SavedEditsReport refused = await _scope.TakeBackAsync(
                Caller,
                (Host, Edit(Host, ScaledBody, "            return factor + 2;")));
            SavedEditsReport next = await _scope.SaveAsync();

            Assert.That(refused.NotLive.Select(edit => edit.File), Is.EquivalentTo(new[] { PathOf(Caller), PathOf(Host) }));
            Assert.That(next.Applied, Is.EquivalentTo(new[] { PathOf(Caller), PathOf(Host) }));
            Assert.That(next.NotLive, Is.Empty);
            Assert.That(new HotReloadCrossFileAddedMemberCaller().Other(), Is.EqualTo(7));
        }

        /// <summary>
        /// What: nothing is said of a script that is taken back when all that was live of it is a new type,
        /// which stays in the running code, neither then nor with the saves after it.
        /// </summary>
        [Test]
        public async Task TakeBack_WhenOnlyANewTypeWasLive_SaysNothing()
        {
            SavedEditsReport withType = await _scope.SaveAsync((Host, WriteHost("type")));
            Assert.That(withType.Applied, Is.EqualTo(new[] { PathOf(Host) }), "Precondition: the type is live.");

            SavedEditsReport takenBack = await _scope.TakeBackAsync(Host);
            SavedEditsReport next = await _scope.SaveAsync((Caller, Edit(Caller, OtherBody, "            return 8;")));

            Assert.That(takenBack.Applied, Is.Empty);
            Assert.That(takenBack.NotLive, Is.Empty);
            Assert.That(next.Applied, Is.EqualTo(new[] { PathOf(Caller) }));
        }

        /// <summary>
        /// What: a declaration that is taken back while a reload goes on that is refused is noticed all the
        /// same, and an answer says that the script nobody touched goes on with the body it had.
        /// </summary>
        [Test]
        public async Task TakeBack_DuringAReloadThatIsRefused_SaysWhatIsMissing()
        {
            await _scope.SaveAsync((Holder, Edit(Holder, BeforeHolderProperty, AddedConst + BeforeHolderProperty)));
            await _scope.SaveAsync((Caller, Edit(Caller, OtherBody, OtherBodyThatReadsTheConst)));

            _scope.TakeBackDuringNextReload(Holder);
            SavedEditsReport refused = await _scope.SaveAsync((Host, Edit(Host, ScaledBody, ScaledBodyThatDoesNotCompile)));
            SavedEditsReport next = await _scope.SaveAsync();

            AssertOnlyNotLive(refused, Host);
            string onCaller = refused.Warnings.Concat(next.Warnings)
                .Single(warning => warning.Contains("Caller.Other(): " + EarlierBody));
            Assert.That(onCaller, Does.Contain("(CS0117: ").And.Contain("'Extra'"));
        }

        /// <summary>
        /// What: when a declaration is taken back that a script nobody touched uses, the answer says that
        /// this script goes on with the body it had and names what is missing now. The saves after it do not
        /// say so again, nor do they ask for the script that was taken back.
        /// </summary>
        [TestCase(AddedConst, OtherBodyThatReadsTheConst, "CS0117")]
        [TestCase(AddedField, OtherBodyThatReadsTheField, "CS1061")]
        [TestCase("        public int Extra => 3;\n\n", OtherBodyThatReadsTheField, "CS1061")]
        [TestCase("        public int Extra() { return 3; }\n\n", "            return new HotReloadCrossFileAddedMemberHolder().Extra();", "CS1061")]
        public async Task TakeBack_WhenAnUntouchedScriptUsesTheDeclaration_SaysOnceWhatIsMissing(string declaration, string use, string code)
        {
            await _scope.SaveAsync(
                (Holder, Edit(Holder, BeforeHolderProperty, declaration + BeforeHolderProperty)),
                (Caller, Edit(Caller, OtherBody, use)));

            SavedEditsReport takenBack = await _scope.TakeBackAsync(Holder);
            SavedEditsReport unrelated = await _scope.SaveAsync((Host, Edit(Host, ScaledBody, "            return factor + 1;")));
            SavedEditsReport next = await _scope.SaveAsync((Host, Edit(Host, ScaledBody, "            return factor + 2;")));

            string onCaller = takenBack.Warnings.Single(warning => warning.Contains("Caller.Other(): " + EarlierBody));
            Assert.That(onCaller, Does.Contain("(" + code + ": ").And.Contain("'Extra'"));
            Assert.That(unrelated.Warnings, Has.None.Contains(EarlierBody));
            Assert.That(next.Warnings, Has.None.Contains(EarlierBody));
            Assert.That(unrelated.Applied, Is.EqualTo(new[] { PathOf(Host) }));
            Assert.That(next.Applied, Is.EqualTo(new[] { PathOf(Host) }));
            Assert.That(new HotReloadCrossFileAddedMemberCaller().Other(), Is.EqualTo(3));
        }

        /// <summary>
        /// What: a script that was not touched and calls what a refused script added goes on as it was and
        /// is neither named nor warned about, however the refused one is broken, even beside another script
        /// that goes live.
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
            Assert.That(report.Warnings, Has.None.Contains(EarlierBody));
            Assert.That(CallThroughCaller(), Is.EqualTo(41));
        }

        /// <summary>
        /// What: the same holds for a property the refused script added.
        /// </summary>
        [Test]
        public async Task Save_WhenAnUntouchedScriptReadsAPropertyOfTheRefusedOne_SaysNothingOfIt()
        {
            const string AddedProperty = "        public int Doubled => 6;\n\n";
            await _scope.SaveAsync(
                (Host, Edit(Host, BeforeHostMethod, AddedProperty + BeforeHostMethod)),
                (Caller, Edit(Caller, OtherBody, "            return new HotReloadCrossFileAddedMemberHost().Doubled;")));

            SavedEditsReport report = await _scope.SaveAsync(
                (Host, Edit(Host, BeforeHostMethod, AddedProperty.Replace("6", "\"no\"") + BeforeHostMethod)),
                (Holder, Edit(Holder, BeforeHolderProperty, AddedField + BeforeHolderProperty)));

            AssertOnlyNotLive(report, Host);
            Assert.That(report.Warnings, Has.None.Contains(EarlierBody));
            Assert.That(new HotReloadCrossFileAddedMemberCaller().Other(), Is.EqualTo(6));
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

        private static string WriteNewScript(string members)
        {
            return "namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload\n{\n"
                + "    public sealed class UncompiledOnSavePlate\n    {\n" + members
                + "        public int Block()\n        {\n            return 5;\n        }\n    }\n}\n";
        }

        // The host with those of a new type, an edited method and a new constant that the text names.
        private static string WriteHost(string edits)
        {
            string host = HotReloadOnSaveE2EScope.ReadSource(Host);
            host = edits.Contains("type") ? Replace(host, BeforeHostType, NewType + BeforeHostType) : host;
            host = edits.Contains("method") ? Replace(host, ScaledBody, "            return factor * 2;") : host;
            return edits.Contains("constant") ? Replace(host, BeforeHostMethod, AddedConst + BeforeHostMethod) : host;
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
