using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

using NUnit.Framework;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// What reload on save learns from the result of one run about each of its files.
    /// </summary>
    public sealed class HotReloadOnSaveRunReaderTests
    {
        private const string Player = "Assets/Game/Player.cs";
        private const string Enemy = "Assets/Game/Enemy.cs";
        private const string Builder = "Assets/Tools/Builder.cs";
        private const string Move = "Player.Move(float)";
        private const string Jump = "Player.Jump()";
        private const string Unapplied = "Edits outside method bodies are not applied.";

        /// <summary>
        /// Verifies that a file whose code the run changed is applied, with the content it held.
        /// </summary>
        [Test]
        public void Read_WhenTheRunChangedTheCode_SaysApplied()
        {
            HotReloadOnSaveOutcome outcome = Read(
                new[] { HotReloadMethodOutcome.Patched(Move, Player) },
                Changed(Player)).Outcomes.Single();

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadOnSaveOutcomeKind.Applied));
            Assert.That(outcome.Path, Is.EqualTo(Player));
            Assert.That(outcome.ContentHash, Is.EqualTo("hash of " + Player));
        }

        /// <summary>
        /// Verifies that a file whose edit is in no method, such as a comment, has nothing to apply.
        /// </summary>
        [Test]
        public void Read_WhenTheRunChangedNothing_SaysNothingToApply()
        {
            HotReloadOnSaveOutcome outcome = Read(Array.Empty<HotReloadMethodOutcome>(), Untouched(Player)).Outcomes.Single();

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadOnSaveOutcomeKind.NothingToApply));
        }

        /// <summary>
        /// Verifies that a refused method makes its file not live and is named with its reason.
        /// </summary>
        [Test]
        public void Read_WhenAMethodWasRefused_NamesItWithTheReason()
        {
            HotReloadOnSaveOutcome outcome = Read(
                new[] { HotReloadMethodOutcome.Skipped(Move, "The signature changed.", Player) },
                Untouched(Player)).Outcomes.Single();

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadOnSaveOutcomeKind.NotLive));
            Assert.That(outcome.Reason, Is.EqualTo("Player.Move(float): The signature changed."));
        }

        /// <summary>
        /// Verifies that a file that is not live as a whole tells whether the run went through it, so that a
        /// warning it does not have does not hold: a skipped method or an edit that waits for a compile leaves
        /// the rest to the run, while a refusal of the file or of its assembly ends it.
        /// </summary>
        [Test]
        public void Read_WhenAFileIsNotLive_TellsWhetherTheRunWentThroughIt()
        {
            HotReloadMethodOutcome skipped = HotReloadMethodOutcome.Skipped(Move, "The signature changed.", Player);
            HotReloadMethodOutcome wholeFile = HotReloadMethodOutcome.Failed("(file)", "It does not parse.", Player);
            HotReloadRunFile withAnEditThatWaits = new HotReloadRunFile(
                Player,
                "hash of " + Player,
                isChanged: true,
                unappliedEdits: new[] { "The initializer of Speed changed." });

            Assert.That(WasProcessed(Untouched(Player), skipped), Is.True);
            Assert.That(WasProcessed(withAnEditThatWaits), Is.True);
            Assert.That(WasProcessed(Untouched(Player), skipped, wholeFile), Is.False);
            Assert.That(WasProcessed(OfRefusedAssembly(Player, "Game"), skipped), Is.False);
        }

        /// <summary>
        /// Verifies that a failure of the whole file is given without a method name, that it comes
        /// before the rows that follow from it, and that those are counted.
        /// </summary>
        [Test]
        public void Read_WhenTheFileItselfWasRefused_GivesThatReasonFirst()
        {
            HotReloadOnSaveOutcome outcome = Read(
                new[]
                {
                    HotReloadMethodOutcome.Skipped(Move, "Nothing of the file was applied.", Player),
                    HotReloadMethodOutcome.Failed(Jump, "CS0103", Player),
                    HotReloadMethodOutcome.Failed("(file)", "The file does not parse.", Player)
                },
                Untouched(Player)).Outcomes.Single();

            Assert.That(outcome.Reason, Is.EqualTo("The file does not parse. (2 more edits of the file are not live.)"));
        }

        /// <summary>
        /// Verifies that a failed method comes before a skipped one, and that the reason says so when
        /// the rest of the file went live.
        /// </summary>
        [Test]
        public void Read_WhenOnlyAPartOfTheFileIsLive_SaysSo()
        {
            HotReloadOnSaveOutcome outcome = Read(
                new[]
                {
                    HotReloadMethodOutcome.Patched("Player.Update()", Player),
                    HotReloadMethodOutcome.Skipped(Move, "The signature changed.", Player),
                    HotReloadMethodOutcome.Failed(Jump, "CS0103", Player)
                },
                Changed(Player)).Outcomes.Single();

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadOnSaveOutcomeKind.NotLive));
            Assert.That(
                outcome.Reason,
                Is.EqualTo("Player.Jump(): CS0103 (1 more edit of the file is not live.) The other edits of the file are live."));
        }

        /// <summary>
        /// Verifies that a file is held back when hot reload applied nothing of its assembly because
        /// it refused another file of it, and that the reason names that one: the file has no row of
        /// its own, like one without an edit.
        /// </summary>
        [Test]
        public void Read_WhenAnotherFileOfTheAssemblyWasRefused_IsHeldBackForThatOne()
        {
            HotReloadOnSaveOutcome[] outcomes = Read(
                new[]
                {
                    HotReloadMethodOutcome.Failed(Move, "CS0103", Player),
                    HotReloadMethodOutcome.Failed("Builder.Build()", "CS0246", Builder)
                },
                OfRefusedAssembly(Player, "Game"),
                OfRefusedAssembly(Enemy, "Game"),
                OfRefusedAssembly(Builder, "Tools")).Outcomes.ToArray();

            Assert.That(
                outcomes.Select(outcome => outcome.Kind),
                Is.EqualTo(new[]
                {
                    HotReloadOnSaveOutcomeKind.NotLive,
                    HotReloadOnSaveOutcomeKind.HeldBack,
                    HotReloadOnSaveOutcomeKind.NotLive
                }));
            Assert.That(outcomes[0].Reason, Is.EqualTo("Player.Move(float): CS0103"));
            Assert.That(outcomes[1].Path, Is.EqualTo(Enemy));
            Assert.That(outcomes[1].ContentHash, Is.EqualTo("hash of " + Enemy));
            Assert.That(
                outcomes[1].Reason,
                Is.EqualTo("Hot reload refused Assets/Game/Player.cs, and it applies the edits of an assembly together or not at all."));
        }

        /// <summary>
        /// Verifies that a file whose own refusals stop no other edit, a skipped method and an edit that
        /// waits for a compile, is held back like one without any: the rest of it can still go live.
        /// </summary>
        [Test]
        public void Read_WhenAFileOfTheRefusedAssemblyOnlySkipsAMethod_IsHeldBack()
        {
            HotReloadOnSaveOutcome[] outcomes = Read(
                new[]
                {
                    HotReloadMethodOutcome.Failed(Move, "CS0103", Player),
                    HotReloadMethodOutcome.Skipped("Enemy.Hit()", "The signature changed.", Enemy)
                },
                OfRefusedAssembly(Player, "Game"),
                new HotReloadRunFile(
                    Enemy,
                    "hash",
                    isChanged: false,
                    unappliedEdits: new[] { Unapplied },
                    refusedAssemblyName: "Game")).Outcomes.ToArray();

            Assert.That(outcomes[1].Kind, Is.EqualTo(HotReloadOnSaveOutcomeKind.HeldBack));
            Assert.That(outcomes[1].Reason, Does.StartWith("Hot reload refused Assets/Game/Player.cs,"));
        }

        /// <summary>
        /// Verifies that skipped methods are the cause when hot reload applied nothing of an assembly and
        /// no file of it says more: their file is not live for them, and the others are held back for it.
        /// </summary>
        [Test]
        public void Read_WhenTheRefusedAssemblyOnlySkippedMethods_HoldsTheOthersBackForThem()
        {
            HotReloadOnSaveOutcome[] outcomes = Read(
                new[] { HotReloadMethodOutcome.Skipped(Move, "The signature changed.", Player) },
                OfRefusedAssembly(Player, "Game"),
                new HotReloadRunFile(
                    Enemy,
                    "hash",
                    isChanged: false,
                    unappliedEdits: new[] { Unapplied },
                    refusedAssemblyName: "Game")).Outcomes.ToArray();

            Assert.That(outcomes[0].Kind, Is.EqualTo(HotReloadOnSaveOutcomeKind.NotLive));
            Assert.That(outcomes[0].Reason, Is.EqualTo("Player.Move(float): The signature changed."));
            Assert.That(outcomes[1].Kind, Is.EqualTo(HotReloadOnSaveOutcomeKind.HeldBack));
            Assert.That(outcomes[1].Reason, Does.StartWith("Hot reload refused Assets/Game/Player.cs,"));
        }

        /// <summary>
        /// Verifies that a file of a refused assembly is held back also when the run took one of its
        /// earlier changes off before the refusal, and when no file of the assembly says why.
        /// </summary>
        [Test]
        public void Read_WhenNoFileOfTheRefusedAssemblySaysWhy_IsHeldBackAllTheSame()
        {
            HotReloadOnSaveOutcome outcome = Read(
                Array.Empty<HotReloadMethodOutcome>(),
                new HotReloadRunFile(Player, "hash", isChanged: true, refusedAssemblyName: "Game")).Outcomes.Single();

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadOnSaveOutcomeKind.HeldBack));
            Assert.That(outcome.Reason, Is.EqualTo("Hot reload refused it without saying why."));
        }

        /// <summary>
        /// Verifies that such a file gives what waits for a compile in it as the reason, when nothing else
        /// says why its assembly was refused.
        /// </summary>
        [Test]
        public void Read_WhenOnlyAnEditThatWaitsForACompileSaysWhy_GivesItAsTheReason()
        {
            HotReloadOnSaveOutcome outcome = Read(
                Array.Empty<HotReloadMethodOutcome>(),
                new HotReloadRunFile(
                    Player,
                    "hash",
                    isChanged: false,
                    unappliedEdits: new[] { Unapplied },
                    refusedAssemblyName: "Game")).Outcomes.Single();

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadOnSaveOutcomeKind.HeldBack));
            Assert.That(outcome.Reason, Is.EqualTo(Unapplied));
        }

        /// <summary>
        /// Verifies that an edit that waits for a compile makes its file not live with the text of the
        /// run as the reason, which is then no warning besides.
        /// </summary>
        [Test]
        public void Read_WhenAnEditWaitsForACompile_SaysNotLive()
        {
            HotReloadOnSaveRun run = HotReloadOnSaveRunReader.Read(
                new HotReloadOrchestratorResult(
                    Array.Empty<HotReloadMethodOutcome>(),
                    new[] { Unapplied, "A warning of the run." },
                    patchedTotal: 0,
                    activePatchTotal: 0,
                    files: new[] { new HotReloadRunFile(Player, "hash", isChanged: false, new[] { Unapplied }) }),
                isAnyLeftOut: false,
                callerWarnings: Array.Empty<string>(),
                oneTimeWarnings: Array.Empty<string>(),
                toProjectRelativeScriptPath: path => path);

            Assert.That(run.Outcomes.Single().Kind, Is.EqualTo(HotReloadOnSaveOutcomeKind.NotLive));
            Assert.That(run.Outcomes.Single().Reason, Is.EqualTo(Unapplied));
            Assert.That(run.Warnings, Is.EqualTo(new[] { "A warning of the run." }));
        }

        /// <summary>
        /// Verifies that the reason is the same whether the run brought the other edits of the file
        /// live or found them live: a new reason would be news in the Console.
        /// </summary>
        [Test]
        public void Read_WhenTheOtherEditsAreLiveAlready_GivesTheSameReasonAsBefore()
        {
            HotReloadRunFile file = new HotReloadRunFile(Player, "hash", isChanged: false, new[] { Unapplied });

            string first = Read(new[] { HotReloadMethodOutcome.Patched(Move, Player) }, file).Outcomes.Single().Reason;
            string second = Read(new[] { HotReloadMethodOutcome.AlreadyActive(Move, Player) }, file).Outcomes.Single().Reason;

            Assert.That(first, Is.EqualTo(Unapplied + " The other edits of the file are live."));
            Assert.That(second, Is.EqualTo(first));
        }

        /// <summary>
        /// Verifies that everything of a file that waits for a compile is named at once: one compile
        /// brings all of it in, so nothing of it shows up later by itself.
        /// </summary>
        [Test]
        public void Read_WhenSeveralEditsWaitForACompile_NamesAllOfThem()
        {
            HotReloadOnSaveOutcome outcome = Read(
                Array.Empty<HotReloadMethodOutcome>(),
                new HotReloadRunFile(Player, "hash", isChanged: false, new[] { Unapplied, "A constant is not applied." }))
                .Outcomes.Single();

            Assert.That(outcome.Reason, Is.EqualTo(Unapplied + " A constant is not applied."));
        }

        /// <summary>
        /// Verifies that a new type that waits for a compile is the reason, without the rows on its
        /// methods, which only follow from it, that its text names the file no second time and ends as a
        /// sentence, and that it is no warning besides.
        /// </summary>
        [Test]
        public void Read_WhenANewTypeWaitsForACompile_GivesThatAsTheReason()
        {
            const string Refused = Player + ": Nested type requires a compile: Game.Player/Shield";
            HotReloadOnSaveRun run = HotReloadOnSaveRunReader.Read(
                new HotReloadOrchestratorResult(
                    new[] { HotReloadMethodOutcome.Patched(Move, Player), OnTypeThatIsMissing("Game.Player+Shield.Block()") },
                    new[] { Refused },
                    patchedTotal: 1,
                    activePatchTotal: 1,
                    files: new[] { new HotReloadRunFile(Player, "hash", isChanged: true, new[] { Refused, Unapplied }) }),
                isAnyLeftOut: false,
                callerWarnings: Array.Empty<string>(),
                oneTimeWarnings: Array.Empty<string>(),
                toProjectRelativeScriptPath: path => path);

            Assert.That(run.Outcomes.Single().Kind, Is.EqualTo(HotReloadOnSaveOutcomeKind.NotLive));
            Assert.That(
                run.Outcomes.Single().Reason,
                Is.EqualTo("Nested type requires a compile: Game.Player/Shield. " + Unapplied + " The other edits of the file are live."));
            Assert.That(run.Warnings, Is.Empty);
        }

        /// <summary>
        /// Verifies that the methods of a new type that is missing are the reason when nothing else says
        /// why it is.
        /// </summary>
        [Test]
        public void Read_WhenOnlyTheMethodsOfAMissingTypeAreNamed_GivesThem()
        {
            HotReloadOnSaveOutcome outcome = Read(
                new[] { OnTypeThatIsMissing("Game.Shield.Block()"), OnTypeThatIsMissing("Game.Shield.Drop()") },
                Untouched(Player)).Outcomes.Single();

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadOnSaveOutcomeKind.NotLive));
            Assert.That(
                outcome.Reason,
                Is.EqualTo("Game.Shield.Block(): Declared on a type that is missing. (1 more edit of the file is not live.)"));
        }

        /// <summary>
        /// Verifies that each file is told its own added messages Unity does not call yet, and that the
        /// line of the run, which names those of all files, is no warning besides.
        /// </summary>
        [Test]
        public void Read_WhenUnityDoesNotCallAddedMessagesYet_TellsEachFileItsOwn()
        {
            HotReloadOnSaveRun run = HotReloadOnSaveRunReader.Read(
                new HotReloadOrchestratorResult(
                    new[]
                    {
                        HotReloadMethodOutcome.Added("Player.OnEnable()", Player, HotReloadUnityMessageNotes.NotForwarded),
                        HotReloadMethodOutcome.Added("Enemy.OnDisable()", Enemy, HotReloadUnityMessageNotes.NotForwarded)
                    },
                    new[] { NotCalledYet("Player.OnEnable(), Enemy.OnDisable()"), "A warning of the run." },
                    patchedTotal: 0,
                    activePatchTotal: 2,
                    files: new[]
                    {
                        new HotReloadRunFile(Player, "hash", isChanged: true, new[] { NotCalledYet("Player.OnEnable()") }),
                        new HotReloadRunFile(Enemy, "hash", isChanged: true, new[] { NotCalledYet("Enemy.OnDisable()") })
                    }),
                isAnyLeftOut: false,
                callerWarnings: Array.Empty<string>(),
                oneTimeWarnings: Array.Empty<string>(),
                toProjectRelativeScriptPath: path => path);

            Assert.That(
                run.Outcomes.Select(outcome => outcome.Kind),
                Is.All.EqualTo(HotReloadOnSaveOutcomeKind.NotLive));
            Assert.That(
                run.Outcomes.Select(outcome => outcome.Reason),
                Is.EqualTo(new[] { NotCalledYet("Player.OnEnable()") + ".", NotCalledYet("Enemy.OnDisable()") + "." }));
            Assert.That(run.Warnings, Is.EqualTo(new[] { "A warning of the run." }));
        }

        /// <summary>
        /// Verifies that an added message Unity does not call is not taken for another edit of the file
        /// that is live, neither in the run that adds it nor in one that finds it added: the same state
        /// has the same reason.
        /// </summary>
        [Test]
        public void Read_WhenAMessageUnityDoesNotCallIsAllThatWasAdded_DoesNotCallTheRestLive()
        {
            HotReloadRunFile file = new HotReloadRunFile(Player, "hash", isChanged: false, new[] { NotCalledYet("Player.OnEnable()") });
            HotReloadAddedMemberInfo member = new HotReloadAddedMemberInfo(
                "Player.OnEnable()",
                Player,
                typeof(HotReloadOnSaveRunReaderTests).GetMethod(
                    nameof(OnEnable__shim0),
                    BindingFlags.Static | BindingFlags.NonPublic));

            string adding = Read(
                new[] { HotReloadMethodOutcome.Added("Player.OnEnable()", Player, HotReloadUnityMessageNotes.NotForwarded) },
                file).Outcomes.Single().Reason;
            string later = Read(
                new[] { HotReloadMethodOutcome.AlreadyActiveAddedMember(member, Player) },
                file).Outcomes.Single().Reason;

            Assert.That(adding, Is.EqualTo(NotCalledYet("Player.OnEnable()") + "."));
            Assert.That(later, Is.EqualTo(adding));
        }

        /// <summary>
        /// Verifies that a file given twice waits for a compile only when it still did as it was read
        /// last.
        /// </summary>
        [Test]
        public void Read_WhenTheEditIsGoneAtTheSecondRead_DoesNotWaitForACompile()
        {
            HotReloadOnSaveOutcome outcome = Read(
                Array.Empty<HotReloadMethodOutcome>(),
                new HotReloadRunFile(Player, "first", isChanged: false, new[] { Unapplied }),
                new HotReloadRunFile(Player, "second", isChanged: false)).Outcomes.Single();

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadOnSaveOutcomeKind.NothingToApply));
        }

        /// <summary>
        /// Verifies that a refused method comes before an edit that waits for a compile anyway, which
        /// is counted.
        /// </summary>
        [Test]
        public void Read_WhenAMethodWasRefusedAsWell_GivesThatReasonFirst()
        {
            HotReloadOnSaveOutcome outcome = Read(
                new[] { HotReloadMethodOutcome.Skipped(Move, "The signature changed.", Player) },
                new HotReloadRunFile(Player, "hash", isChanged: false, new[] { Unapplied })).Outcomes.Single();

            Assert.That(
                outcome.Reason,
                Is.EqualTo("Player.Move(float): The signature changed. (1 more edit of the file is not live.)"));
        }

        /// <summary>
        /// Verifies that a refused new type makes the file that declares it not live.
        /// </summary>
        [Test]
        public void Read_WhenANewTypeWasRefused_NamesIt()
        {
            HotReloadOnSaveOutcome outcome = ReadTypes(
                Array.Empty<HotReloadMethodOutcome>(),
                HotReloadIntroducedTypeOutcome.Failed("Game.Boss", "Game", Player, "CS0246")).Outcomes.Single();

            Assert.That(outcome.Kind, Is.EqualTo(HotReloadOnSaveOutcomeKind.NotLive));
            Assert.That(outcome.Reason, Is.EqualTo("Game.Boss: CS0246"));
        }

        /// <summary>
        /// Verifies that a refused type that belongs to no known file is no failure of another one.
        /// </summary>
        [Test]
        public void Read_WhenARefusedTypeHasNoFile_LeavesTheOthersAlone()
        {
            HotReloadOnSaveOutcome outcome = ReadTypes(
                Array.Empty<HotReloadMethodOutcome>(),
                HotReloadIntroducedTypeOutcome.Failed("Game.Boss", "Game", string.Empty, "CS0246")).Outcomes.Single();

            Assert.That(outcome.Path, Is.EqualTo(Player));
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadOnSaveOutcomeKind.NothingToApply));
        }

        /// <summary>
        /// Verifies that a new type of the file that is live, since this run or an earlier one, counts
        /// as the part of the file that is.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void Read_WhenANewTypeIsLive_SaysThatAPartOfTheFileIs(bool isLiveAlready)
        {
            HotReloadOnSaveOutcome outcome = ReadTypes(
                new[] { HotReloadMethodOutcome.Skipped(Move, "The signature changed.", Player) },
                isLiveAlready
                    ? HotReloadIntroducedTypeOutcome.AlreadyActive("Game.Boss", "Game", Player, bodyEdited: false)
                    : HotReloadIntroducedTypeOutcome.Introduced("Game.Boss", "Game", Player)).Outcomes.Single();

            Assert.That(
                outcome.Reason,
                Is.EqualTo("Player.Move(float): The signature changed. The other edits of the file are live."));
        }

        /// <summary>
        /// Verifies that a reason names the script the way the outcome does, without the folders the
        /// project lies in: it goes into every response until the edit is live.
        /// </summary>
        [Test]
        public void Read_WhenTheReasonHoldsTheFullPath_ShortensIt()
        {
            const string Error = "(12,29): error CS1525: Invalid expression term ';'";
            HotReloadOnSaveOutcome outcome = Read(
                new[] { HotReloadMethodOutcome.Failed("(file)", Path.GetFullPath(Player) + Error, Player) },
                Untouched(Player)).Outcomes.Single();

            Assert.That(outcome.Reason, Is.EqualTo(Player + Error));
        }

        /// <summary>
        /// Verifies that a refusal without a text still says that there was one.
        /// </summary>
        [Test]
        public void Read_WhenARefusalHasNoReason_StillGivesOne()
        {
            HotReloadOnSaveOutcome outcome = Read(
                new[] { HotReloadMethodOutcome.Failed("(file)", string.Empty, Player) },
                Untouched(Player)).Outcomes.Single();

            Assert.That(outcome.Reason, Is.Not.Empty);
        }

        /// <summary>
        /// Verifies that a file the run brought in to apply its earlier changes again stays live when
        /// one of its methods is skipped, as its earlier patches keep running, and that it is not
        /// live after a failure, which takes them off.
        /// </summary>
        [TestCase(false, HotReloadOnSaveOutcomeKind.Applied)]
        [TestCase(true, HotReloadOnSaveOutcomeKind.NotLive)]
        public void Read_WhenAnotherFileCameAlong_OnlyAFailureTakesItOff(bool fails, HotReloadOnSaveOutcomeKind expected)
        {
            HotReloadMethodOutcome enemyRow = fails
                ? HotReloadMethodOutcome.Failed("Enemy.Attack()", "CS0103", Enemy)
                : HotReloadMethodOutcome.Skipped("Enemy.Attack()", "Kept.", Enemy);
            HotReloadOrchestratorResult result = new HotReloadOrchestratorResult(
                new[] { HotReloadMethodOutcome.Patched(Move, Player), enemyRow },
                Array.Empty<string>(),
                patchedTotal: 1,
                activePatchTotal: 1,
                reappliedSiblingPaths: new[] { Enemy },
                activePatchSiblingPaths: new[] { Enemy },
                files: new[] { Changed(Player), Changed(Enemy) });

            HotReloadOnSaveRun run = HotReloadOnSaveRunReader.Read(
                result,
                isAnyLeftOut: false,
                callerWarnings: Array.Empty<string>(),
                oneTimeWarnings: Array.Empty<string>(),
                toProjectRelativeScriptPath: path => path);

            Assert.That(run.Outcomes.Single(outcome => outcome.Path == Enemy).Kind, Is.EqualTo(expected));
        }

        /// <summary>
        /// Verifies that rows with absolute paths are matched to the project-relative file.
        /// </summary>
        [Test]
        public void Read_WhenARowNamesTheFileByItsAbsolutePath_FindsTheFile()
        {
            HotReloadOnSaveRun run = HotReloadOnSaveRunReader.Read(
                Result(
                    new[] { HotReloadMethodOutcome.Skipped(Move, "The signature changed.", "/project/" + Player) },
                    new[] { Untouched(Player) }),
                isAnyLeftOut: false,
                callerWarnings: Array.Empty<string>(),
                oneTimeWarnings: Array.Empty<string>(),
                toProjectRelativeScriptPath: path => path.Replace("/project/", string.Empty));

            Assert.That(run.Outcomes.Single().Kind, Is.EqualTo(HotReloadOnSaveOutcomeKind.NotLive));
        }

        /// <summary>
        /// Verifies that a file given twice has one outcome, with the content that was read last.
        /// </summary>
        [Test]
        public void Read_WhenAFileWasGivenTwice_HasOneOutcome()
        {
            HotReloadOnSaveRun run = Read(
                Array.Empty<HotReloadMethodOutcome>(),
                new HotReloadRunFile(Player, "first", isChanged: true),
                new HotReloadRunFile(Player, "second", isChanged: false));

            Assert.That(run.Outcomes.Single().ContentHash, Is.EqualTo("second"));
            Assert.That(run.Outcomes.Single().Kind, Is.EqualTo(HotReloadOnSaveOutcomeKind.Applied));
        }

        /// <summary>
        /// Verifies that a run counts as too early only when nothing but the busy Editor stopped it.
        /// </summary>
        [TestCase(false, true)]
        [TestCase(true, false)]
        public void Read_WhenUnityWasCompiling_IsNotReadyUnlessSomethingElseFailedToo(bool failsToo, bool expected)
        {
            List<HotReloadMethodOutcome> rows = new List<HotReloadMethodOutcome>
            {
                HotReloadMethodOutcome.FailedBecause("(file)", HotReloadFailureDescription.EditorNotReady("Compiling."), Player)
            };
            if (failsToo)
            {
                rows.Add(HotReloadMethodOutcome.Failed("(file)", "The file does not parse.", Enemy));
            }

            Assert.That(Read(rows, Untouched(Player), Untouched(Enemy)).IsEditorNotReady, Is.EqualTo(expected));
        }

        /// <summary>
        /// Verifies that a run that also refused a new type did not come too early: waiting would not
        /// change that.
        /// </summary>
        [Test]
        public void Read_WhenUnityWasCompilingAndANewTypeFailed_IsNotTooEarly()
        {
            HotReloadOnSaveRun run = ReadTypes(
                new[] { HotReloadMethodOutcome.FailedBecause("(file)", HotReloadFailureDescription.EditorNotReady("Compiling."), Player) },
                HotReloadIntroducedTypeOutcome.Failed("Game.Boss", "Game", Player, "CS0246"));

            Assert.That(run.IsEditorNotReady, Is.False);
        }

        /// <summary>
        /// Verifies that a run with nothing refused is not taken for one that came too early.
        /// </summary>
        [Test]
        public void Read_WhenNothingFailed_IsNotTooEarly()
        {
            Assert.That(
                Read(new[] { HotReloadMethodOutcome.Patched(Move, Player) }, Changed(Player)).IsEditorNotReady,
                Is.False);
        }

        /// <summary>
        /// Verifies that the warnings hold those of the run, those the caller has to act on, and one
        /// line per note on methods that will not run again by themselves, but neither the note that an
        /// added Unity message works nor the words on unchanged files that were taken along or, as
        /// something of them is not live, read again, nor those on a baseline that no file of its kind has
        /// or on a new constant, which a script saved later can use all the same.
        /// </summary>
        [Test]
        public void Read_CollectsWarningsAndNotes()
        {
            const string Note = "It takes effect only for newly created objects.";
            const string TakenAlong = "Also re-applied 1 unchanged file(s).";
            string readAgain = string.Format(HotReloadConstants.UnchangedSourceNonBaselineWarningFormat, Player);
            string onNewType = string.Format(HotReloadConstants.IntroducedTypeSourceNoBaselineWarningFormat, "Player.cs", "Game");
            string onFieldsOnly = string.Format(HotReloadConstants.NoCompiledMethodBodyBaselineWarningFormat, "Player.cs", "Game");
            string onOldSnapshot = string.Format(HotReloadConstants.NoVerifiedSourceSnapshotMismatchWarningFormat, "Player.cs", "Game");
            string onNewConst = "const Player.Speed exists only in the edited source. " + HotReloadConstants.NewConstWarningEnding;
            HotReloadOnSaveRun run = HotReloadOnSaveRunReader.Read(
                new HotReloadOrchestratorResult(
                    new[]
                    {
                        HotReloadMethodOutcome.Patched("Player.Start()", Player, Note),
                        HotReloadMethodOutcome.Patched("Player.Awake()", Player, Note),
                        HotReloadMethodOutcome.Added("Player.Update()", Player, HotReloadUnityMessageNotes.Forwarded),
                        HotReloadMethodOutcome.Added("Player.OnEnable()", Player, HotReloadUnityMessageNotes.NotForwarded)
                    },
                    new[] { TakenAlong, readAgain, onNewType, onFieldsOnly, onNewConst, onOldSnapshot, "A warning of the run." },
                    patchedTotal: 2,
                    activePatchTotal: 2,
                    files: new[] { Changed(Player) },
                    siblingWarnings: new[] { TakenAlong }),
                isAnyLeftOut: false,
                callerWarnings: new[] { "Arm the pause point again." },
                oneTimeWarnings: new[] { "The pause point moved." },
                toProjectRelativeScriptPath: path => path);

            Assert.That(
                run.Warnings,
                Is.EqualTo(new[]
                {
                    onOldSnapshot,
                    "A warning of the run.",
                    "Arm the pause point again.",
                    "Player.Start(), Player.Awake(): " + Note
                }));
            Assert.That(run.OneTimeWarnings, Is.EqualTo(new[] { "The pause point moved." }));
        }

        /// <summary>
        /// Verifies that the skipped methods of a file nobody saved that go on running an earlier body are
        /// named with the reason, one line for those with the same one, instead of the line of the run
        /// that points to its rows.
        /// </summary>
        [Test]
        public void Read_WhenMethodsOfAnUntouchedFileKeepAnEarlierBody_SaysWhy()
        {
            HotReloadOnSaveRun run = ReadBesideAnUntouchedFile(
                HotReloadMethodOutcome.Patched(Move, Player),
                isLeftOut: false,
                isAssemblyRefused: false,
                HotReloadMethodOutcome.Skipped("Enemy.Attack()", "Cannot be told apart.", Enemy).KeepingEarlierBody(),
                HotReloadMethodOutcome.Skipped("Enemy.Rest()", "Cannot be told apart.", Enemy).KeepingEarlierBody(),
                HotReloadMethodOutcome.Skipped("Enemy.Walk()", "Has no earlier body.", Enemy));

            Assert.That(run.Warnings, Is.EqualTo(new[]
            {
                "A warning of the run.",
                "Enemy.Attack(), Enemy.Rest(): What runs is still the body an earlier reload applied. Cannot be told apart."
            }));
        }

        /// <summary>
        /// Verifies that such a method that needs what another file holds is left out where a file is
        /// refused, which is not live for a reason of its own, also in the reload that is made without
        /// that file, and is named when there is none.
        /// </summary>
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(false, false)]
        public void Read_WhenAKeptBodyNeedsWhatAnotherFileHolds_NamesItOnlyWithoutARefusedFile(bool isRefused, bool isLeftOut)
        {
            HotReloadOnSaveRun run = ReadBesideAnUntouchedFile(
                isRefused
                    ? HotReloadMethodOutcome.Failed(Move, "CS0103", Player)
                    : HotReloadMethodOutcome.Patched(Move, Player),
                isLeftOut,
                isAssemblyRefused: false,
                HotReloadMethodOutcome.Skipped("Enemy.Attack()", "Calls what was skipped.", Enemy)
                    .WithWorkerReason(ReasonOf(HotReloadWorkerReasonCode.AddedMethodUnavailableAddedCall))
                    .KeepingEarlierBody());

            Assert.That(
                run.Warnings.Any(warning => warning.StartsWith("Enemy.Attack(): ", StringComparison.Ordinal)),
                Is.EqualTo(!isRefused && !isLeftOut));
        }

        /// <summary>
        /// Verifies that a method that uses a name that is gone is named with the words of the compiler,
        /// also beside a refused file, as that one has nothing to do with it.
        /// </summary>
        [TestCase(true)]
        [TestCase(false)]
        public void Read_WhenAKeptBodyUsesANameThatIsGone_GivesTheWordsOfTheCompiler(bool isRefused)
        {
            HotReloadOnSaveRun run = ReadBesideAnUntouchedFile(
                isRefused
                    ? HotReloadMethodOutcome.Failed(Move, "CS0103", Player)
                    : HotReloadMethodOutcome.Patched(Move, Player),
                isLeftOut: false,
                isAssemblyRefused: false,
                HotReloadMethodOutcome.Skipped("Enemy.Attack()", "Pass the file to --files.", Enemy)
                    .WithWorkerReason(ReasonOf(HotReloadWorkerReasonCode.MethodTransformSiblingBodyUnbound, "CS1061: No 'Speed'."))
                    .KeepingEarlierBody());

            Assert.That(run.Warnings.Last(), Is.EqualTo(
                "Enemy.Attack(): What runs is still the body an earlier reload applied. "
                + "The method does not compile with what was saved since (CS1061: No 'Speed'.)."));
        }

        /// <summary>
        /// Verifies that no method of a refused assembly is named so: nothing of the assembly changed, and
        /// the reload that is made without the refused file says it.
        /// </summary>
        [Test]
        public void Read_WhenTheAssemblyOfAKeptBodyWasRefused_SaysNothingOfIt()
        {
            HotReloadOnSaveRun run = ReadBesideAnUntouchedFile(
                HotReloadMethodOutcome.Failed(Move, "CS0103", Player),
                isLeftOut: false,
                isAssemblyRefused: true,
                HotReloadMethodOutcome.Skipped("Enemy.Attack()", "Cannot be told apart.", Enemy).KeepingEarlierBody());

            Assert.That(run.Warnings, Is.EqualTo(new[] { "A warning of the run." }));
        }

        /// <summary>
        /// Verifies that a method of a saved file that goes on running an earlier body is not named so: the
        /// file is said not to be live, with that method and its reason.
        /// </summary>
        [Test]
        public void Read_WhenTheKeptBodyIsInASavedFile_OnlySaysThatTheFileIsNotLive()
        {
            HotReloadOnSaveRun run = Read(
                new[] { HotReloadMethodOutcome.Skipped(Move, "Cannot be told apart.", Player).KeepingEarlierBody() },
                Untouched(Player));

            Assert.That(run.Outcomes.Single().Reason, Is.EqualTo(Move + ": Cannot be told apart."));
            Assert.That(run.Warnings, Is.Empty);
        }

        /// <summary>
        /// Verifies that a note on very many methods names the first ones and counts the rest, as it is
        /// one line of a response.
        /// </summary>
        [TestCase(5, "M0(), M1(), M2(), M3(), M4(): Note.")]
        [TestCase(7, "M0(), M1(), M2(), M3(), M4() and 2 more: Note.")]
        public void Read_WhenManyMethodsShareANote_CountsTheRest(int methodCount, string expected)
        {
            HotReloadMethodOutcome[] rows = Enumerable.Range(0, methodCount)
                .Select(index => HotReloadMethodOutcome.Patched("M" + index + "()", Player, "Note."))
                .ToArray();

            Assert.That(Read(rows, Changed(Player)).Warnings, Is.EqualTo(new[] { expected }));
        }

        // A run of a saved file and of one that came along for its live changes, with the line of the run
        // on the methods it skipped.
        private static HotReloadOnSaveRun ReadBesideAnUntouchedFile(
            HotReloadMethodOutcome saved,
            bool isLeftOut,
            bool isAssemblyRefused,
            params HotReloadMethodOutcome[] untouched)
        {
            string keepsEarlierBody = string.Format(HotReloadConstants.SkippedMethodKeepsActivePatchWarningFormat, untouched[0].Method);
            return HotReloadOnSaveRunReader.Read(
                new HotReloadOrchestratorResult(
                    new[] { saved }.Concat(untouched).ToArray(),
                    new[] { keepsEarlierBody, "A warning of the run." },
                    patchedTotal: 0,
                    activePatchTotal: 1,
                    reappliedSiblingPaths: new[] { Enemy },
                    activePatchSiblingPaths: new[] { Enemy },
                    files: isAssemblyRefused
                        ? new[] { OfRefusedAssembly(Player, "Game"), OfRefusedAssembly(Enemy, "Game") }
                        : new[] { Changed(Player), Untouched(Enemy) }),
                isAnyLeftOut: isLeftOut,
                callerWarnings: Array.Empty<string>(),
                oneTimeWarnings: Array.Empty<string>(),
                toProjectRelativeScriptPath: path => path);
        }

        private static HotReloadWorkerReasonFacts ReasonOf(HotReloadWorkerReasonCode code, params string[] args)
        {
            return HotReloadWorkerReasonFacts.From(new TransformWorkerReasonDto { code = code, args = args });
        }

        // What the worker makes of a private OnEnable added to a MonoBehaviour.
        private static void OnEnable__shim0(MonoBehaviour __uloopInstance)
        {
        }

        private static string NotCalledYet(string labels)
        {
            return "Added Unity messages not invoked until 'uloop compile': " + labels;
        }

        private static HotReloadMethodOutcome OnTypeThatIsMissing(string method)
        {
            return HotReloadMethodOutcome.Skipped(method, "Declared on a type that is missing.", Player)
                .WithWorkerReason(HotReloadWorkerReasonFacts.From(
                    new TransformWorkerReasonDto { code = HotReloadWorkerReasonCode.AddedMethodTypeNotIntroduced }));
        }

        // A run of one file that declares new types.
        private static HotReloadOnSaveRun ReadTypes(
            IReadOnlyList<HotReloadMethodOutcome> rows,
            params HotReloadIntroducedTypeOutcome[] types)
        {
            return HotReloadOnSaveRunReader.Read(
                new HotReloadOrchestratorResult(
                    rows,
                    Array.Empty<string>(),
                    patchedTotal: 0,
                    activePatchTotal: 0,
                    introducedTypes: types,
                    files: new[] { Untouched(Player) }),
                isAnyLeftOut: false,
                callerWarnings: Array.Empty<string>(),
                oneTimeWarnings: Array.Empty<string>(),
                toProjectRelativeScriptPath: path => path);
        }

        private static HotReloadOnSaveRun Read(
            IReadOnlyList<HotReloadMethodOutcome> rows,
            params HotReloadRunFile[] files)
        {
            return HotReloadOnSaveRunReader.Read(
                Result(rows, files),
                isAnyLeftOut: false,
                callerWarnings: Array.Empty<string>(),
                oneTimeWarnings: Array.Empty<string>(),
                toProjectRelativeScriptPath: path => path);
        }

        private static bool WasProcessed(HotReloadRunFile file, params HotReloadMethodOutcome[] rows)
        {
            HotReloadOnSaveOutcome outcome = Read(rows, file).Outcomes.Single();
            Assert.That(outcome.Kind, Is.EqualTo(HotReloadOnSaveOutcomeKind.NotLive), "Precondition: it is not live.");
            return outcome.WasProcessed;
        }

        private static HotReloadOrchestratorResult Result(
            IReadOnlyList<HotReloadMethodOutcome> rows,
            IReadOnlyList<HotReloadRunFile> files)
        {
            return new HotReloadOrchestratorResult(rows, Array.Empty<string>(), patchedTotal: 0, activePatchTotal: 0, files: files);
        }

        private static HotReloadRunFile Changed(string path)
        {
            return new HotReloadRunFile(path, "hash of " + path, isChanged: true);
        }

        private static HotReloadRunFile Untouched(string path)
        {
            return new HotReloadRunFile(path, "hash of " + path, isChanged: false);
        }

        private static HotReloadRunFile OfRefusedAssembly(string path, string assemblyName)
        {
            return new HotReloadRunFile(path, "hash of " + path, isChanged: false, refusedAssemblyName: assemblyName);
        }
    }
}
