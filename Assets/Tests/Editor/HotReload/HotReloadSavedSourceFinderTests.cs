using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// Which scripts of a project on disk count as saved but not compiled, look after look.
    /// </summary>
    public sealed class HotReloadSavedSourceFinderTests
    {
        private const string Player = "Assets/Game/Player.cs";
        private const string Enemy = "Assets/Game/Enemy.cs";
        private const string Added = "Assets/Game/Added.cs";
        private const string SnapshotDirectory = "Game-mvid";
        private const string Compiled = "compiled";

        private static readonly DateTime CompiledAt = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime BeforeCompile = CompiledAt.AddHours(-1);

        private string _projectRoot;
        private DateTime _now;
        private HotReloadSavedSourceFinder _finder;
        private HotReloadCompiledScripts _compiled;

        [SetUp]
        public void SetUp()
        {
            _projectRoot = Path.Combine(Path.GetTempPath(), "hot-reload-saved-" + Guid.NewGuid().ToString("N"));
            _now = CompiledAt;
            WriteCompiled(Player);
            WriteCompiled(Enemy);
            AgeFolder("Assets");
            AgeFolder("Assets/Game");
            _compiled = DescribeCompile(Player, Enemy);
            _finder = new HotReloadSavedSourceFinder(_projectRoot, () => _now);
        }

        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_projectRoot, recursive: true);
        }

        /// <summary>
        /// Verifies that scripts that hold what the last compile read are not reported.
        /// </summary>
        [Test]
        public void Find_WhenNothingWasSaved_FindsNothing()
        {
            Assert.That(Find(), Is.Empty);
            Assert.That(Find(), Is.Empty);
        }

        /// <summary>
        /// Verifies that a script saved before the first look is found, with the age of its save.
        /// </summary>
        [Test]
        public void Find_WhenAScriptWasSavedBeforeTheFirstLook_ReportsItWithItsAge()
        {
            Save(Player, "v1", 30);
            _now = CompiledAt.AddSeconds(32);

            HotReloadSavedSource found = Find().Single();

            Assert.That(found.Path, Is.EqualTo(Player));
            Assert.That(found.IsBackAtCompiled, Is.False);
            Assert.That(found.SecondsSinceWritten, Is.EqualTo(2).Within(0.01));
        }

        /// <summary>
        /// Verifies that a save between two looks is found, that the content keeps its identity until
        /// the next save, and that other content gets another one.
        /// </summary>
        [Test]
        public void Find_WhenAScriptIsSavedAgain_ReportsAnotherContent()
        {
            Find();
            Save(Player, "v1", 1);
            string first = Find().Single().ContentId;
            string repeated = Find().Single().ContentId;
            Save(Player, "v2", 2);
            string second = Find().Single().ContentId;

            Assert.That(repeated, Is.EqualTo(first));
            Assert.That(second, Is.Not.EqualTo(first));
        }

        /// <summary>
        /// Verifies that a script that was emptied is found, compiled or new: that is a save like any
        /// other.
        /// </summary>
        [TestCase(Player)]
        [TestCase(Added)]
        public void Find_WhenTheSavedScriptIsEmpty_ReportsIt(string path)
        {
            Find();
            Save(path, string.Empty, 1);

            Assert.That(Find().Single().Path, Is.EqualTo(path));
        }

        /// <summary>
        /// Verifies that a save is found by its length when the write time stays, as after a tool that
        /// restores the times of files.
        /// </summary>
        [Test]
        public void Find_WhenTheWriteTimeStays_ReportsAnotherLength()
        {
            Find();
            Write(Player, Compiled + " and more", BeforeCompile);

            Assert.That(Find().Single().Path, Is.EqualTo(Player));
        }

        /// <summary>
        /// Verifies that saving the compiled content again, as a formatter or an undo does, is not
        /// reported.
        /// </summary>
        [Test]
        public void Find_WhenTheCompiledContentIsSavedAgain_FindsNothing()
        {
            Find();
            Save(Player, "v1", 1);
            Find();
            Save(Player, Compiled, 2);

            Assert.That(Find(), Is.Empty);
        }

        /// <summary>
        /// Verifies that a script that a reload changed and that holds its compiled content again is
        /// reported as such, because the change of the reload is still in the running code.
        /// </summary>
        [Test]
        public void Find_WhenAReloadedScriptIsBackAtItsCompiledContent_SaysSo()
        {
            Find();
            Save(Player, "v1", 1);
            Find();
            Save(Player, Compiled, 2);

            HotReloadSavedSource found = FindWithReloaded(Player).Single();

            Assert.That(found.Path, Is.EqualTo(Player));
            Assert.That(found.IsBackAtCompiled, Is.True);
            Assert.That(found.ContentId, Is.EqualTo(HashOf(Compiled)), "a reload names the content the same way");
        }

        /// <summary>
        /// Verifies that a script hot reload only reads again, such as one that got a constant, is reported
        /// too when it holds its compiled content again: another script can use the constant. Once it was
        /// read with that content, there is nothing left to find out.
        /// </summary>
        [Test]
        public void Find_WhenAScriptThatIsOnlyReadIsBackAtItsCompiledContent_ReportsItUntilItWasReadSo()
        {
            Dictionary<string, string> readHashByPath = new Dictionary<string, string> { { Player, HashOf("v1") } };
            Save(Player, "v1", 1);
            Assert.That(FindWith(readHashByPath).Single().IsBackAtCompiled, Is.False);

            Save(Player, Compiled, 2);
            HotReloadSavedSource[] before = FindWith(readHashByPath).ToArray();
            HotReloadSavedSource[] repeated = FindWith(readHashByPath).ToArray();
            readHashByPath[Player] = HashOf(Compiled);

            Assert.That(before.Select(source => source.Path), Is.EqualTo(new[] { Player }));
            Assert.That(before.Single().IsBackAtCompiled, Is.True);
            Assert.That(repeated.Select(source => source.ContentId), Is.EqualTo(new[] { before.Single().ContentId }));
            Assert.That(FindWith(readHashByPath), Is.Empty);
        }

        /// <summary>
        /// Verifies that a script at its compiled content that hot reload goes by, but that cannot be read
        /// now, counts as saved until it can be read, like every other one.
        /// </summary>
        [Test]
        public void Find_WhileAReloadedScriptAtItsCompiledContentIsLocked_ReportsItAsChanged()
        {
            Find();

            using (Lock(Player))
            {
                Assert.That(FindWithReloaded(Player).Single().IsBackAtCompiled, Is.False);
            }

            Assert.That(FindWithReloaded(Player).Single().IsBackAtCompiled, Is.True);
        }

        /// <summary>
        /// Verifies that the hash of the compiled content is not that of an earlier compile: a script can be
        /// back at what another compile read.
        /// </summary>
        [Test]
        public void Find_WhenTheScriptIsBackAtItsCompiledContentTwice_NamesWhatItHoldsNow()
        {
            string first = FindWithReloaded(Player).Single().ContentId;
            Save(Player, "v1", 1);
            FindWithReloaded(Player);
            WriteSnapshot(SnapshotDirectory, Player, "v2");
            Save(Player, "v2", 2);

            HotReloadSavedSource second = FindWithReloaded(Player).Single();

            Assert.That(second.IsBackAtCompiled, Is.True);
            Assert.That(second.ContentId, Is.EqualTo(HashOf("v2")).And.Not.EqualTo(first));
        }

        /// <summary>
        /// Verifies that a script that a reload changed and that was saved again is reported once, as
        /// the change it holds now.
        /// </summary>
        [Test]
        public void Find_WhenAReloadedScriptIsSavedAgain_ReportsItOnce()
        {
            Save(Player, "v1", 1);
            Find();
            Save(Player, "v2", 2);

            HotReloadSavedSource found = FindWithReloaded(Player).Single();

            Assert.That(found.IsBackAtCompiled, Is.False);
        }

        /// <summary>
        /// Verifies that every changed script is reported, although one hot reload compares only the
        /// first ones of an assembly: the caller has to know how many there are.
        /// </summary>
        [Test]
        public void Find_WhenVeryManyScriptsWereSaved_ReportsAllOfThem()
        {
            string[] paths = Enumerable.Range(0, 60).Select(index => "Assets/Game/Many" + index + ".cs").ToArray();
            foreach (string path in paths)
            {
                WriteCompiled(path);
                Save(path, "v1", 1);
            }

            _compiled = DescribeCompile(paths);

            Assert.That(Find(), Has.Count.EqualTo(60));
        }

        /// <summary>
        /// Verifies that a deleted script is not reported, not even when a reload has changed it: there
        /// is no content to bring live.
        /// </summary>
        [Test]
        public void Find_WhenAScriptIsDeleted_FindsNothing()
        {
            Save(Player, "v1", 1);
            Find();
            File.Delete(AbsolutePath(Player));

            Assert.That(Find(), Is.Empty);
            Assert.That(FindWithReloaded(Player), Is.Empty);
        }

        /// <summary>
        /// Verifies that scripts of two assemblies that were saved together are both reported, and stay
        /// reported: each is compared with the compile of its own assembly.
        /// </summary>
        [Test]
        public void Find_WhenScriptsOfTwoAssembliesWereSaved_ReportsBoth()
        {
            const string OtherSnapshotDirectory = "Other-mvid";
            const string Other = "Assets/Other/Other.cs";
            WriteSnapshot(OtherSnapshotDirectory, Other, Compiled);
            Save(Other, "v1", 1);
            Save(Player, "v1", 1);
            _compiled = new HotReloadCompiledScripts(
                new[]
                {
                    new HotReloadSnapshotAssembly(SnapshotDirectory, new[] { Player, Enemy }),
                    new HotReloadSnapshotAssembly(OtherSnapshotDirectory, new[] { Other })
                },
                new[] { new[] { Player, Enemy }, new[] { Other } },
                CompiledAt.Ticks);

            Assert.That(Find().Select(source => source.Path), Is.EqualTo(new[] { Player, Other }));
            Assert.That(Find().Select(source => source.Path), Is.EqualTo(new[] { Player, Other }), "it stays reported");
        }

        /// <summary>
        /// Verifies that a script listed for two assemblies is reported once.
        /// </summary>
        [Test]
        public void Find_WhenTwoAssembliesListTheSameScript_ReportsItOnce()
        {
            Save(Player, "v1", 1);
            _compiled = new HotReloadCompiledScripts(
                new[]
                {
                    new HotReloadSnapshotAssembly(SnapshotDirectory, new[] { Player }),
                    new HotReloadSnapshotAssembly(SnapshotDirectory, new[] { Player })
                },
                new[] { new[] { Player, Enemy } },
                CompiledAt.Ticks);

            Assert.That(Find(), Has.Count.EqualTo(1));
        }

        /// <summary>
        /// Verifies that a saved script that cannot be read now, as while another program writes it,
        /// counts as saved, so that no command runs on the old code without a word, and that its
        /// content is new once it can be read.
        /// </summary>
        [TestCase(Player)]
        [TestCase(Added)]
        public void Find_WhileAScriptIsLocked_ReportsItAndItsContentAfterwards(string path)
        {
            Find();
            Save(path, "v1", 1);
            _now = CompiledAt.AddSeconds(1);
            string lockedContentId;
            using (Lock(path))
            {
                HotReloadSavedSource locked = Find().Single();
                lockedContentId = locked.ContentId;
                Assert.That(locked.Path, Is.EqualTo(path));
                Assert.That(locked.SecondsSinceWritten, Is.EqualTo(0).Within(0.1));
                Assert.That(Find().Single().ContentId, Is.EqualTo(lockedContentId), "the same save is no news");
            }

            string contentId = Find().Single().ContentId;
            Assert.That(contentId, Is.Not.EqualTo(lockedContentId));
            Assert.That(Find().Single().ContentId, Is.EqualTo(contentId));
        }

        /// <summary>
        /// Verifies that a script that cannot be read keeps no other script from being found with its
        /// content.
        /// </summary>
        [Test]
        public void Find_WhileOneScriptIsLocked_ReadsTheOthers()
        {
            Find();
            Save(Player, "v1", 1);
            Save(Enemy, "v1", 1);
            string enemyContentId;
            using (Lock(Player))
            {
                IReadOnlyList<HotReloadSavedSource> found = Find();
                Assert.That(found.Select(source => source.Path), Is.EquivalentTo(new[] { Player, Enemy }));
                enemyContentId = found.Single(source => source.Path == Enemy).ContentId;
            }

            Assert.That(Find().Single(source => source.Path == Enemy).ContentId, Is.EqualTo(enemyContentId));
        }

        /// <summary>
        /// Verifies that a deleted script does not count as saved because another one is locked.
        /// </summary>
        [Test]
        public void Find_WhileOneScriptIsLocked_LeavesOutADeletedOne()
        {
            Find();
            Save(Player, "v1", 1);
            File.Delete(AbsolutePath(Enemy));
            using (Lock(Player))
            {
                Assert.That(Find().Single().Path, Is.EqualTo(Player));
            }
        }

        /// <summary>
        /// Verifies that a script added after the last compile is found, beside compiled ones and in
        /// a folder above them, before and after the first look.
        /// </summary>
        [TestCase(Added, true)]
        [TestCase(Added, false)]
        [TestCase("Assets/Above.cs", true)]
        [TestCase("Assets/Above.cs", false)]
        public void Find_WhenAScriptWasAdded_ReportsIt(string path, bool isAddedBeforeFirstLook)
        {
            if (!isAddedBeforeFirstLook)
            {
                Find();
            }

            Save(path, "v1", 1);

            Assert.That(Find().Single().Path, Is.EqualTo(path));
            Assert.That(Find().Single().Path, Is.EqualTo(path), "it stays reported");
        }

        /// <summary>
        /// Verifies that scripts added to two folders between two looks are both found.
        /// </summary>
        [Test]
        public void Find_WhenScriptsWereAddedToTwoFolders_ReportsBoth()
        {
            Find();
            Save("Assets/Above.cs", "v1", 1);
            Save(Added, "v1", 1);

            Assert.That(Find().Select(source => source.Path), Is.EquivalentTo(new[] { "Assets/Above.cs", Added }));
        }

        /// <summary>
        /// Verifies that a folder that is deleted again leaves nothing behind and does not keep other
        /// saves from being found.
        /// </summary>
        [Test]
        public void Find_WhenAnAddedFolderIsDeleted_GoesOnWithTheOthers()
        {
            Save("Assets/Game/New/First.cs", "v1", 1);
            Find();
            Directory.Delete(AbsolutePath("Assets/Game/New"), recursive: true);
            Save(Player, "v1", 2);

            Assert.That(Find().Select(source => source.Path), Is.EqualTo(new[] { Player }));
        }

        /// <summary>
        /// Verifies that a package put into the project is left to Unity, which has to resolve its
        /// packages before any script of it belongs to an assembly.
        /// </summary>
        [Test]
        public void Find_WhenAPackageWasAdded_LeavesItOut()
        {
            const string Tool = "Packages/tool/Tool.cs";
            WriteCompiled(Tool);
            AgeFolder("Packages");
            AgeFolder("Packages/tool");
            _compiled = DescribeCompile(Tool);
            Find();
            Save("Packages/added/Added.cs", "v1", 1);

            Assert.That(Find(), Is.Empty);
        }

        /// <summary>
        /// Verifies that an added script is watched like the others: another save gives it another
        /// content, and deleting it ends the report.
        /// </summary>
        [Test]
        public void Find_WhenAnAddedScriptIsSavedAgainAndDeleted_FollowsIt()
        {
            Save(Added, "v1", 1);
            string first = Find().Single().ContentId;
            Save(Added, "v2", 2);
            string second = Find().Single().ContentId;
            File.Delete(AbsolutePath(Added));

            Assert.That(second, Is.Not.EqualTo(first));
            Assert.That(Find(), Is.Empty);
        }

        /// <summary>
        /// Verifies that scripts in a new folder are found, however deep, and later ones in it too.
        /// </summary>
        [Test]
        public void Find_WhenAFolderWithScriptsWasAdded_ReportsThem()
        {
            Find();
            Save("Assets/Game/New/Deep/First.cs", "v1", 1);
            string[] first = Find().Select(source => source.Path).ToArray();
            Save("Assets/Game/New/Deep/Second.cs", "v1", 2);
            string[] both = Find().Select(source => source.Path).ToArray();

            Assert.That(first, Is.EqualTo(new[] { "Assets/Game/New/Deep/First.cs" }));
            Assert.That(both, Is.EquivalentTo(new[] { "Assets/Game/New/Deep/First.cs", "Assets/Game/New/Deep/Second.cs" }));
        }

        /// <summary>
        /// Verifies that a new script in an older folder without scripts, which no look finds, is watched
        /// from the moment a reload has brought it in, and so is its folder: somebody named it to hot
        /// reload once and does not expect to do so for every save.
        /// </summary>
        [Test]
        public void Find_WhenAReloadBroughtInAScriptNoLookFinds_FollowsItAndItsFolder()
        {
            const string Loader = "Assets/Textures/Loader.cs";
            const string Cache = "Assets/Textures/Cache.cs";
            Directory.CreateDirectory(AbsolutePath("Assets/Textures"));
            AgeFolder("Assets");
            Save(Loader, "v1", 1);
            Assert.That(Find(), Is.Empty);

            string first = FindWithReloaded(Loader).Single().ContentId;
            Save(Loader, "v2", 2);
            string second = FindWithReloaded(Loader).Single().ContentId;
            Save(Cache, "v1", 3);

            Assert.That(second, Is.Not.EqualTo(first));
            Assert.That(
                FindWithReloaded(Loader).Select(source => source.Path),
                Is.EquivalentTo(new[] { Loader, Cache }));
        }

        /// <summary>
        /// Verifies that a script Unity left out of the compile, such as one for another platform, is
        /// not taken for a new one.
        /// </summary>
        [Test]
        public void Find_WhenAnUncompiledScriptIsOlderThanTheCompile_LeavesItOut()
        {
            Write(Added, "for another platform", BeforeCompile);

            Assert.That(Find(), Is.Empty);
        }

        /// <summary>
        /// Verifies that files Unity never imports are left out.
        /// </summary>
        [TestCase("Assets/Game/.Hidden.cs")]
        [TestCase("Assets/Game/Samples~/Sample.cs")]
        [TestCase("Assets/Game/.git/Hook.cs")]
        [TestCase("Assets/Game/Notes.txt")]
        public void Find_WhenUnityWouldNotImportTheFile_LeavesItOut(string path)
        {
            Find();
            Save(path, "v1", 1);

            Assert.That(Find(), Is.Empty);
        }

        /// <summary>
        /// Verifies that scripts of packages that hot reload does not touch are not taken for new
        /// ones when they share a folder with editable scripts.
        /// </summary>
        [Test]
        public void Find_WhenAnotherAssemblyCompiledTheScript_LeavesItOut()
        {
            Save(Added, "v1", 1);
            _compiled = new HotReloadCompiledScripts(
                new[] { new HotReloadSnapshotAssembly(SnapshotDirectory, new[] { Player, Enemy }) },
                new[] { new[] { Player, Enemy }, new[] { Added } },
                CompiledAt.Ticks);

            Assert.That(Find(), Is.Empty);
        }

        /// <summary>
        /// Verifies that after another compile the scripts are compared with that one.
        /// </summary>
        [Test]
        public void Find_AfterAnotherCompile_StartsFromIt()
        {
            const string NextSnapshotDirectory = "Game-next-mvid";
            Save(Player, "v1", 1);
            Save(Added, "v1", 1);
            Assert.That(Find(), Has.Count.EqualTo(2));

            string[] paths = { Player, Enemy, Added };
            WriteSnapshot(NextSnapshotDirectory, Player, "v1");
            WriteSnapshot(NextSnapshotDirectory, Enemy, Compiled);
            WriteSnapshot(NextSnapshotDirectory, Added, "v1");
            _compiled = new HotReloadCompiledScripts(
                new[] { new HotReloadSnapshotAssembly(NextSnapshotDirectory, paths) },
                new[] { paths },
                CompiledAt.AddSeconds(5).Ticks);

            Assert.That(Find(), Is.Empty);
        }

        private IReadOnlyList<HotReloadSavedSource> Find()
        {
            return FindWith(new Dictionary<string, string>());
        }

        // While a change of these scripts is live.
        private IReadOnlyList<HotReloadSavedSource> FindWithReloaded(params string[] paths)
        {
            return FindWith(new Dictionary<string, string>(), paths);
        }

        // While hot reload only reads these scripts again, each with the content given by its hash.
        private IReadOnlyList<HotReloadSavedSource> FindWith(Dictionary<string, string> readHashByPath, params string[] reloadedPaths)
        {
            return _finder.Find(_compiled, new HotReloadRememberedScripts(readHashByPath, reloadedPaths));
        }

        private static string HashOf(string content)
        {
            return new HotReloadSourceContentHasher().ComputeContentHash(Encoding.UTF8.GetBytes(content));
        }

        private static HotReloadCompiledScripts DescribeCompile(params string[] paths)
        {
            return new HotReloadCompiledScripts(
                new[] { new HotReloadSnapshotAssembly(SnapshotDirectory, paths) },
                new[] { paths },
                CompiledAt.Ticks);
        }

        // Puts a script and the snapshot of it in place, as they are after a compile.
        private void WriteCompiled(string path)
        {
            Write(path, Compiled, BeforeCompile);
            WriteSnapshot(SnapshotDirectory, path, Compiled);
        }

        private void WriteSnapshot(string directoryName, string path, string content)
        {
            string directory = Path.Combine(HotReloadSourceSnapshotLayout.Root(_projectRoot), directoryName);
            Directory.CreateDirectory(directory);
            File.WriteAllText(HotReloadSourceSnapshotLayout.SourcePath(directory, path), content);
        }

        private void Save(string path, string content, int secondsAfterCompile)
        {
            Write(path, content, CompiledAt.AddSeconds(secondsAfterCompile));
        }

        private void Write(string path, string content, DateTime writtenAtUtc)
        {
            string absolutePath = AbsolutePath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(absolutePath));
            File.WriteAllText(absolutePath, content);
            File.SetLastWriteTimeUtc(absolutePath, writtenAtUtc);
        }

        private void AgeFolder(string path)
        {
            Directory.SetLastWriteTimeUtc(AbsolutePath(path), BeforeCompile);
        }

        // Keeps everybody else from reading the script, as a program does on Windows while it writes one.
        private IDisposable Lock(string path)
        {
            return new FileStream(AbsolutePath(path), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }

        private string AbsolutePath(string path)
        {
            return Path.Combine(_projectRoot, path.Replace('/', Path.DirectorySeparatorChar));
        }
    }
}
