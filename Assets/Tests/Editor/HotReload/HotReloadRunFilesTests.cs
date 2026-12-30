using System.Collections.Generic;
using System.Linq;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Which files the result of a run names, and which of them changed the running code.
    /// </summary>
    public sealed class HotReloadRunFilesTests
    {
        private const string Player = "Assets/Game/Player.cs";
        private const string Enemy = "Assets/Game/Enemy.cs";

        private HotReloadDomainTestScope _domainScope;

        [SetUp]
        public void SetUp()
        {
            _domainScope = new HotReloadDomainTestScope();
        }

        [TearDown]
        public void TearDown()
        {
            _domainScope.Dispose();
        }

        /// <summary>
        /// Verifies that a run names the files it was given and those it brought along, each with the
        /// hash of what it read.
        /// </summary>
        [Test]
        public void BuildResult_NamesRequestedFilesAndSiblings()
        {
            HotReloadRunAccumulator run = CreateRun();
            run.Add(Player, FileResult(patchedCount: 0, hash: "player"));
            run.AddReappliedSibling(Enemy, FileResult(patchedCount: 0, hash: "enemy"));

            IReadOnlyList<HotReloadRunFile> files = run.BuildResult("correlation").Files;

            Assert.That(files.Select(file => file.ProjectRelativePath), Is.EqualTo(new[] { Player, Enemy }));
            Assert.That(files.Select(file => file.ContentSha256), Is.EqualTo(new[] { "player", "enemy" }));
            Assert.That(files.Any(file => file.IsChanged), Is.False);
        }

        /// <summary>
        /// Verifies that every way a file can change the running code counts: a patch, a patch taken
        /// off, an added field or constant, an added method and a new type.
        /// </summary>
        [Test]
        public void BuildResult_WhenAFileChangedTheRunningCode_SaysSo()
        {
            HotReloadFileProcessResult[] changes =
            {
                FileResult(patchedCount: 1),
                FileResult(revertedUnchangedCount: 1),
                FileResult(addedFieldNames: new[] { "Player._speed" }),
                FileResult(addedConstNames: new[] { "Player.Max" }),
                FileResult(row: HotReloadMethodOutcome.Added("Player.Jump()", Player)),
                FileResult(type: HotReloadIntroducedTypeOutcome.Introduced("Game.Boss", "Game", Player))
            };

            foreach (HotReloadFileProcessResult change in changes)
            {
                HotReloadRunAccumulator run = CreateRun();
                run.Add(Player, change);

                Assert.That(run.BuildResult("correlation").Files.Single().IsChanged, Is.True);
            }
        }

        /// <summary>
        /// Verifies that rows that only say what is there already, or what was refused, are no change.
        /// </summary>
        [Test]
        public void BuildResult_WhenNothingNewWasApplied_SaysUnchanged()
        {
            HotReloadFileProcessResult[] results =
            {
                FileResult(row: HotReloadMethodOutcome.AlreadyActive("Player.Move()", Player)),
                FileResult(row: HotReloadMethodOutcome.Skipped("Player.Move()", "The signature changed.", Player)),
                FileResult(type: HotReloadIntroducedTypeOutcome.AlreadyActive("Game.Boss", "Game", Player, bodyEdited: false)),
                FileResult(type: HotReloadIntroducedTypeOutcome.Failed("Game.Boss", "Game", Player, "CS0246"))
            };

            foreach (HotReloadFileProcessResult result in results)
            {
                HotReloadRunAccumulator run = CreateRun();
                run.Add(Player, result);

                Assert.That(run.BuildResult("correlation").Files.Single().IsChanged, Is.False);
            }
        }

        private static HotReloadRunAccumulator CreateRun()
        {
            HotReloadServices services = HotReloadCompositionRoot.Services;
            return new HotReloadRunAccumulator(
                services.Domain,
                services.Patcher,
                services.UnityMessageForwarding,
                autoRefreshHeldAtStart: false);
        }

        private static HotReloadFileProcessResult FileResult(
            int patchedCount = 0,
            int revertedUnchangedCount = 0,
            string[] addedFieldNames = null,
            string[] addedConstNames = null,
            HotReloadMethodOutcome row = null,
            HotReloadIntroducedTypeOutcome type = null,
            string hash = null)
        {
            return new HotReloadFileProcessResult(
                row == null ? new List<HotReloadMethodOutcome>() : new List<HotReloadMethodOutcome> { row },
                new List<string>(),
                patchedCount,
                addedFieldNames: addedFieldNames,
                addedConstNames: addedConstNames,
                revertedUnchangedCount: revertedUnchangedCount,
                introducedTypes: type == null ? null : new[] { type },
                sourceContentSha256: hash);
        }
    }
}
