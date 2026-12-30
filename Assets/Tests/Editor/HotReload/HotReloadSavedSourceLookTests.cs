using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

using NUnit.Framework;

using UnityEditor.Compilation;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.ToolContracts;

using UnityCompilationAssembly = UnityEditor.Compilation.Assembly;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor.HotReload
{
    /// <summary>
    /// What a look for saved scripts makes sure of before it compares them, and when it learns that
    /// there was another compile.
    /// </summary>
    public sealed class HotReloadSavedSourceLookTests
    {
        private const string Old = "Assets/Old.cs";
        private const string Added = "Assets/Added.cs";
        private const string CompiledDll = "Library/ScriptAssemblies/Game.dll";

        private string _projectRoot;
        private IReadOnlyList<UnityCompilationAssembly> _assemblies;
        private int _compileReads;
        private HotReloadDomainTestScope _domain;
        private IDisposable _capture;

        [SetUp]
        public void SetUp()
        {
            _projectRoot = Path.Combine(Path.GetTempPath(), "hot-reload-look-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(_projectRoot, "Assets"));
            PlantCompiledAssembly();
            File.WriteAllText(Path.Combine(_projectRoot, Old), "compiled");
            File.WriteAllText(Path.Combine(_projectRoot, Added), "new");
            _assemblies = CompileOf(Old);
            _compileReads = 0;
            _domain = new HotReloadDomainTestScope();
            CaptureWith(() => true);
        }

        [TearDown]
        public void TearDown()
        {
            _capture.Dispose();
            _domain.Dispose();
            Directory.Delete(_projectRoot, recursive: true);
        }

        /// <summary>
        /// Verifies that a look compares the scripts with the last compile and reads that compile
        /// once, because reading it holds up the main thread.
        /// </summary>
        [Test]
        public void FindAsync_WhileThereIsNoOtherCompile_ReadsTheCompileOnce()
        {
            HotReloadSavedSourceLook look = CreateLook(Task.CompletedTask);

            string[] first = PathsOf(look.FindAsync());
            string[] second = PathsOf(look.FindAsync());

            Assert.That(first, Is.EqualTo(new[] { Added }));
            Assert.That(second, Is.EqualTo(new[] { Added }));
            Assert.That(_compileReads, Is.EqualTo(1));
        }

        /// <summary>
        /// Verifies that the first look after another compile compares with that one.
        /// </summary>
        [Test]
        public void FindAsync_AfterAnotherCompile_ComparesWithIt()
        {
            HotReloadSavedSourceLook look = CreateLook(Task.CompletedTask);
            look.FindAsync();
            _assemblies = CompileOf(Old, Added);

            Assert.That(PathsOf(look.FindAsync()), Is.Empty);
            Assert.That(_compileReads, Is.EqualTo(2));
        }

        /// <summary>
        /// Verifies that a look at which Unity names no assemblies, as it does while it compiles, still
        /// compares with the last compile: the game goes on running that one, and a look that finds
        /// nothing would take every edit that is not live for gone.
        /// </summary>
        [Test]
        public void FindAsync_WhileUnityNamesNoAssemblies_ComparesWithTheLastCompile()
        {
            HotReloadSavedSourceLook look = CreateLook(Task.CompletedTask);
            look.FindAsync();
            IReadOnlyList<UnityCompilationAssembly> lastCompile = _assemblies;
            _assemblies = Array.Empty<UnityCompilationAssembly>();

            string[] whileCompiling = PathsOf(look.FindAsync());
            _assemblies = lastCompile;
            string[] afterwards = PathsOf(look.FindAsync());

            Assert.That(whileCompiling, Is.EqualTo(new[] { Added }));
            Assert.That(afterwards, Is.EqualTo(new[] { Added }));
            Assert.That(_compileReads, Is.EqualTo(1));
        }

        /// <summary>
        /// Verifies that a script is found that holds its compiled content again after a reload read it,
        /// also when all that is live of it is a new type, for which hot reload keeps no record of the
        /// file it came from.
        /// </summary>
        [TestCase(true)]
        [TestCase(false)]
        public void FindAsync_WhenAReloadedScriptIsBackAtItsCompiledContent_FindsIt(bool isOnlyATypeLive)
        {
            HotReloadSavedSourceLook look = CreateLook(Task.CompletedTask);
            Assert.That(PathsOf(look.FindAsync()), Is.EqualTo(new[] { Added }), "Precondition: it is as compiled.");

            if (isOnlyATypeLive)
            {
                IntroduceTypeOf(Old);
            }
            else
            {
                RecordReloadOf(Old, "edited", isFullyApplied: false);
            }

            Assert.That(PathsOf(look.FindAsync()), Is.EquivalentTo(new[] { Old, Added }));
        }

        /// <summary>
        /// Verifies that a look tells a script of which a change is live from one whose edit was only tried,
        /// since only the first is different after the reload that takes the edit off. A new type counts as
        /// the second: it stays in the running code.
        /// </summary>
        [TestCase("nothing", false)]
        [TestCase("a type", false)]
        [TestCase("a method", true)]
        public void FindAsync_WhenATriedScriptIsBackAtItsCompiledContent_TellsWhetherAChangeWasLive(string live, bool hadLiveChange)
        {
            RecordReloadOf(Old, "edited", isFullyApplied: false);
            if (live == "a type")
            {
                IntroduceTypeOf(Old);
            }
            else if (live == "a method")
            {
                AddMethodTo(Old);
            }

            Task<HotReloadSavedSources> look = CreateLook(Task.CompletedTask).FindAsync();

            Assert.That(PathsOf(look), Does.Contain(Old));
            Assert.That(look.Result.Sources.Single(source => source.Path == Old).HadLiveChange, Is.EqualTo(hadLiveChange));
        }

        /// <summary>
        /// Verifies that a script at its compiled content is found when the reload that read it so was
        /// refused, as it can have taken changes of the script off and said that it is not live, but not when
        /// that reload has applied all of it.
        /// </summary>
        [TestCase(false, true)]
        [TestCase(true, false)]
        public void FindAsync_WhenTheLastReloadReadTheCompiledContent_FindsItUnlessAllWasApplied(bool isFullyApplied, bool isFound)
        {
            RecordReloadOf(Old, HashOf("compiled"), isFullyApplied);

            string[] found = PathsOf(CreateLook(Task.CompletedTask).FindAsync());

            Assert.That(found, Is.EquivalentTo(isFound ? new[] { Old, Added } : new[] { Added }));
        }

        /// <summary>
        /// Verifies that a script at its compiled content is found too when all that hot reload knows of it is
        /// what it declared at the last reload, but not one hot reload has read as it is, also when a type it
        /// declared before that is still there.
        /// </summary>
        [TestCase("with a constant", false, true)]
        [TestCase("compiled", false, false)]
        [TestCase("compiled", true, false)]
        public void FindAsync_WhenHotReloadOnlyReadsTheScriptAgain_FindsItUnlessItWasReadSo(
            string readContent,
            bool hasNewType,
            bool isFound)
        {
            HotReloadCompositionRoot.Services.Domain.CompanionSources.Record(Old, HashOf(readContent));
            if (hasNewType)
            {
                IntroduceTypeOf(Old);
            }

            string[] found = PathsOf(CreateLook(Task.CompletedTask).FindAsync());

            Assert.That(found, Is.EquivalentTo(isFound ? new[] { Old, Added } : new[] { Added }));
        }

        /// <summary>
        /// Verifies that nothing is compared before the list of the assemblies is rebuilt after a
        /// domain reload: asking Unity for it instead can stop the main thread for long.
        /// </summary>
        [Test]
        public void FindAsync_BeforeTheAssemblyListIsRebuilt_Waits()
        {
            // Never completed, and nothing waits for the look, so it ends with this test.
            TaskCompletionSource<bool> listReady = new TaskCompletionSource<bool>();

            Task<HotReloadSavedSources> found = CreateLook(listReady.Task).FindAsync();

            Assert.That(found.IsCompleted, Is.False);
            Assert.That(_compileReads, Is.Zero);
        }

        /// <summary>
        /// Verifies that a look fails with the cause when the sources of the last compile could not
        /// be read, since everything compared with nothing would look unchanged.
        /// </summary>
        [Test]
        public void FindAsync_WhenTheCompiledSourcesCannotBeRead_FailsWithTheCause()
        {
            _capture.Dispose();
            CaptureWith(() => throw new IOException("disk full"));

            Task<HotReloadSavedSources> found = CreateLook(Task.CompletedTask).FindAsync();

            Assert.That(found.IsFaulted, Is.True);
            Assert.That(found.Exception.GetBaseException().Message, Is.EqualTo("disk full"));
        }

        private static string HashOf(string content)
        {
            return new HotReloadSourceContentHasher().ComputeContentHash(Encoding.UTF8.GetBytes(content));
        }

        private static void AddMethodTo(string path)
        {
            MethodInfo anyMethod = typeof(HotReloadSavedSourceLookTests).GetMethod(
                nameof(HashOf),
                BindingFlags.Static | BindingFlags.NonPublic);
            new HotReloadDomainTestAccess().RegisterAddedMember(path, "Old.Added()", anyMethod, path);
        }

        private static void RecordReloadOf(string path, string contentHash, bool isFullyApplied)
        {
            HotReloadCompositionRoot.Services.Domain.AppliedSources.RecordAppliedSource(
                path,
                contentHash,
                isFullyApplied,
                path,
                Array.Empty<HotReloadUnappliedRow>(),
                Array.Empty<string>());
        }

        private static void IntroduceTypeOf(string path)
        {
            HotReloadIntroducedTypeArtifact artifact = new HotReloadIntroducedTypeArtifact(
                typeof(HotReloadSavedSourceLookTests).Assembly,
                "look-artifact.dll",
                "look-artifact.pdb",
                new List<HotReloadIntroducedTypeDescriptor>
                {
                    new HotReloadIntroducedTypeDescriptor(
                        "Game",
                        "look-original-mvid",
                        "Game.Introduced",
                        path,
                        "look-fingerprint",
                        "public class Introduced { }")
                });
            HotReloadDomain domain = HotReloadCompositionRoot.Services.Domain;
            domain.IntroducedTypes.RegisterPrepared(artifact);
            domain.IntroducedTypes.Activate(artifact);
        }

        private HotReloadSavedSourceLook CreateLook(Task assemblyListReady)
        {
            return new HotReloadSavedSourceLook(
                _projectRoot,
                assemblyListReady,
                () => HotReloadCompositionRoot.Services,
                () => _assemblies,
                ReadCompileStart,
                work => Task.FromResult(work()));
        }

        private HotReloadCompileStart ReadCompileStart()
        {
            _compileReads++;
            return HotReloadCompileStart.At(DateTime.UtcNow.AddMinutes(-1).Ticks);
        }

        private void CaptureWith(Func<bool> capture)
        {
            _capture = HotReloadServicesTestScope.BeginWithSourceSnapshotCapture(
                HotReloadSourceSnapshotCaptureTestDoubles.CompletingSynchronously(capture));
        }

        // Hot reload looks at the scripts of assemblies that have their output on disk only.
        private void PlantCompiledAssembly()
        {
            string dllPath = Path.Combine(_projectRoot, CompiledDll);
            Directory.CreateDirectory(Path.GetDirectoryName(dllPath));
            string anyDllPath = typeof(HotReloadSavedSourceLookTests).Assembly.Location;
            File.Copy(anyDllPath, dllPath);
            File.Copy(Path.ChangeExtension(anyDllPath, ".pdb"), Path.ChangeExtension(dllPath, ".pdb"));
        }

        private static IReadOnlyList<UnityCompilationAssembly> CompileOf(params string[] scripts)
        {
            return new[]
            {
                new UnityCompilationAssembly(
                    "Game",
                    CompiledDll,
                    scripts,
                    Array.Empty<string>(),
                    Array.Empty<UnityCompilationAssembly>(),
                    Array.Empty<string>(),
                    AssemblyFlags.None)
            };
        }

        // Every part of the look ends on the calling thread here, so it is over when it returns.
        private static string[] PathsOf(Task<HotReloadSavedSources> look)
        {
            Assert.That(look.Status, Is.EqualTo(TaskStatus.RanToCompletion), look.Exception?.ToString());
            return look.Result.Sources.Select(source => source.Path).ToArray();
        }
    }
}
