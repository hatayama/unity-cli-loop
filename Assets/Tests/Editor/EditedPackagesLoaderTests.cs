using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

using io.github.hatayama.UnityCliLoop.FirstPartyTools;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Tests when compile makes Unity load packages, and what it reports about them.
    /// </summary>
    [TestFixture]
    public sealed class EditedPackagesLoaderTests
    {
        private FakePackageManager _packageManager;
        private InMemoryEditedPackagesStateStore _state;
        private EditedPackagesLoader _loader;

        [SetUp]
        public void SetUp()
        {
            _packageManager = new FakePackageManager { Files = "original" };
            _packageManager.Loaded["com.example.kept"] = FakePackageManager.Package("1.0.0");
            _state = new InMemoryEditedPackagesStateStore();
            _loader = new EditedPackagesLoader(_packageManager, _state);
            _loader.RememberFilesLoadedAtEditorStart();
        }

        /// <summary>
        /// Verifies the files an Editor started with count as loaded until one of them is edited, also after a
        /// domain reload that follows the edit.
        /// </summary>
        [Test]
        public void HasEditedPackages_IsTrueOnlyAfterTheFilesChanged()
        {
            Assert.That(_loader.HasEditedPackages(), Is.False);

            _packageManager.Files = "edited";
            _loader.RememberFilesLoadedAtEditorStart();

            Assert.That(_loader.HasEditedPackages(), Is.True);
        }

        /// <summary>
        /// Verifies a load names every package it added, removed or changed, and leaves nothing to load.
        /// </summary>
        [Test]
        public async Task LoadAsync_WhenPackagesChanged_NamesThem()
        {
            _packageManager.Loaded["com.example.old"] = FakePackageManager.Package("3.0.0");
            _packageManager.Loaded["com.example.upgraded"] = FakePackageManager.Package("1.0.0");
            _packageManager.Loaded["com.example.moved"] = FakePackageManager.Package("1.0.0");
            _packageManager.Files = "edited";
            _packageManager.OnLoad = () =>
            {
                _packageManager.Loaded.Remove("com.example.old");
                _packageManager.Loaded["com.example.upgraded"] = FakePackageManager.Package("1.1.0");
                _packageManager.Loaded["com.example.moved"] = new LoadedPackage { Version = "1.0.0", Source = "local" };
                _packageManager.Loaded["com.example.new"] = FakePackageManager.Package("2.0.0");
                return Array.Empty<string>();
            };

            EditedPackagesLoadResult result = await _loader.LoadAsync(null, CancellationToken.None);

            Assert.That(result.CanCompile, Is.True);
            Assert.That(result.PackagesNote, Is.EqualTo(
                "Packages loaded before this compile: added com.example.new 2.0.0; removed com.example.old 3.0.0; " +
                "changed com.example.moved 1.0.0 (same version from another source), com.example.upgraded 1.0.0 -> 1.1.0."));
            Assert.That(_loader.HasEditedPackages(), Is.False);
        }

        /// <summary>
        /// Verifies a load that Unity ended with a domain reload is confirmed by the next one, which reports the
        /// packages and the Warning of the interrupted compile although it finds nothing left to change itself.
        /// </summary>
        [Test]
        public async Task LoadAsync_AfterADomainReloadEndedTheFirstLoad_ReportsWhatTheFirstLoadChanged()
        {
            _packageManager.Files = "edited";
            _packageManager.OnLoad = () =>
            {
                _packageManager.Loaded["com.example.new"] = FakePackageManager.Package("2.0.0");
                throw new OperationCanceledException();
            };
            await LoadInterruptedAsync("Play Mode was stopped.");
            EditedPackagesLoader loaderAfterReload = new(_packageManager, _state);
            loaderAfterReload.RememberFilesLoadedAtEditorStart();
            _packageManager.OnLoad = () => Array.Empty<string>();

            Assert.That(loaderAfterReload.HasEditedPackages(), Is.True);
            EditedPackagesLoadResult result = await loaderAfterReload.LoadAsync(null, CancellationToken.None);

            Assert.That(result.PackagesNote, Does.Contain("added com.example.new 2.0.0"));
            Assert.That(result.Warning, Is.EqualTo("Play Mode was stopped."));
            Assert.That(loaderAfterReload.HasEditedPackages(), Is.False);
        }

        /// <summary>
        /// Verifies a failed load returns Unity's reasons and is tried again by the next compile, even when the
        /// files are back to what the Editor started with: the failed load may have dropped packages.
        /// </summary>
        [Test]
        public async Task LoadAsync_WhenUnityCannotLoadAPackage_ReturnsTheReasonAndLoadsAgainAfterTheRepair()
        {
            _packageManager.Files = "broken";
            _packageManager.OnLoad = () => new[] { "com.example.nope: cannot be found" };

            EditedPackagesLoadResult failed = await _loader.LoadAsync(null, CancellationToken.None);

            Assert.That(failed.CanCompile, Is.False);
            Assert.That(failed.Errors, Is.EqualTo(new[] { "com.example.nope: cannot be found" }));
            _packageManager.Files = "original";
            _packageManager.OnLoad = () => Array.Empty<string>();
            Assert.That(_loader.HasEditedPackages(), Is.True);
            EditedPackagesLoadResult repaired = await _loader.LoadAsync(null, CancellationToken.None);
            Assert.That(repaired.CanCompile, Is.True);
            Assert.That(repaired.PackagesNote, Is.EqualTo("Packages loaded before this compile: no package changed."));
            Assert.That(_loader.HasEditedPackages(), Is.False);
        }

        /// <summary>
        /// Verifies files that changed while Unity loaded them are loaded again: the lock file Unity writes, or an
        /// edit made in the meantime.
        /// </summary>
        [Test]
        public async Task LoadAsync_WhenTheFilesChangeDuringTheLoad_LoadsAgain()
        {
            _packageManager.Files = "edited";
            _packageManager.OnLoad = () =>
            {
                _packageManager.Files = "edited with lock file";
                return Array.Empty<string>();
            };

            EditedPackagesLoadResult result = await _loader.LoadAsync(null, CancellationToken.None);

            Assert.That(result.CanCompile, Is.True);
            Assert.That(_packageManager.LoadCount, Is.EqualTo(2));
            Assert.That(_loader.HasEditedPackages(), Is.False);
        }

        /// <summary>
        /// Verifies files that never settle end in a failure instead of a compile of unknown packages.
        /// </summary>
        [Test]
        public async Task LoadAsync_WhenTheFilesNeverSettle_Fails()
        {
            _packageManager.Files = "edited";
            _packageManager.OnLoad = () =>
            {
                _packageManager.Files += "!";
                return Array.Empty<string>();
            };

            EditedPackagesLoadResult result = await _loader.LoadAsync(null, CancellationToken.None);

            Assert.That(result.CanCompile, Is.False);
            Assert.That(result.Errors[0], Does.Contain("kept changing"));
        }

        /// <summary>
        /// Verifies packages Unity loaded by itself count as loaded, and that setting the files back to what the
        /// Editor started with afterwards counts as an edit.
        /// </summary>
        [Test]
        public void HasEditedPackages_AfterUnityLoadedAnEditByItself_ComparesWithThatEdit()
        {
            _packageManager.Files = "edited";
            _loader.NoteRegistrationStarted();
            EditedPackagesLoader loaderAfterReload = new(_packageManager, _state);
            loaderAfterReload.RememberFilesLoadedAtEditorStart();
            loaderAfterReload.RememberRegisteredFiles();

            Assert.That(loaderAfterReload.MustLoad(), Is.False);
            Assert.That(loaderAfterReload.HasEditedPackages(), Is.False);

            _packageManager.Files = "original";

            Assert.That(loaderAfterReload.HasEditedPackages(), Is.True);
        }

        /// <summary>
        /// Verifies the packages an Editor registers while it starts, which begins before any script runs, leave
        /// nothing to load.
        /// </summary>
        [Test]
        public void MustLoad_AfterTheRegistrationOfTheEditorStart_IsFalse()
        {
            _loader.RememberRegisteredFiles();

            Assert.That(_loader.MustLoad(), Is.False);
        }

        /// <summary>
        /// Verifies the files do not count as loaded when Unity could load only some of the packages, neither as
        /// they are nor after they are back to what the Editor started with, also after a domain reload.
        /// </summary>
        [Test]
        public void HasEditedPackages_AfterUnityLoadedOnlySomePackagesByItself_IsTrueForAnyFiles()
        {
            _packageManager.Files = "edited";
            _packageManager.AllLoaded = false;
            _loader.NoteRegistrationStarted();
            _loader.RememberRegisteredFiles();
            _loader.RememberFilesLoadedAtEditorStart();

            Assert.That(_loader.HasEditedPackages(), Is.True);

            _packageManager.Files = "original";

            Assert.That(_loader.HasEditedPackages(), Is.True);
        }

        /// <summary>
        /// Verifies an edit made while Unity was still importing the packages of an earlier one is not taken as
        /// loaded.
        /// </summary>
        [Test]
        public void HasEditedPackages_WhenTheFilesChangedWhileUnityLoadedThem_IsTrue()
        {
            _packageManager.Files = "edited";
            _loader.NoteRegistrationStarted();
            _packageManager.Files = "edited again";
            _loader.RememberRegisteredFiles();

            Assert.That(_loader.HasEditedPackages(), Is.True);
        }

        /// <summary>
        /// Verifies a load by compile that a domain reload ended is still confirmed and reported by the next
        /// compile, although Unity has told by then that the packages are registered.
        /// </summary>
        [Test]
        public async Task MustLoad_WhenUnityRegisteredThePackagesOfAnInterruptedLoad_IsTrueUntilItIsReported()
        {
            _packageManager.Files = "edited";
            _packageManager.OnLoad = () =>
            {
                _loader.NoteRegistrationStarted();
                _packageManager.Loaded["com.example.new"] = FakePackageManager.Package("2.0.0");
                throw new OperationCanceledException();
            };
            await LoadInterruptedAsync(null);
            _loader.RememberRegisteredFiles();
            _packageManager.OnLoad = () => Array.Empty<string>();

            Assert.That(_loader.HasEditedPackages(), Is.False);
            Assert.That(_loader.MustLoad(), Is.True);
            EditedPackagesLoadResult result = await _loader.LoadAsync(null, CancellationToken.None);

            Assert.That(result.PackagesNote, Does.Contain("added com.example.new 2.0.0"));
            Assert.That(_loader.MustLoad(), Is.False);
        }

        /// <summary>
        /// Verifies packages that could not be loaded without the network are loaded again with it, instead of
        /// only being asked about again, and that the second answer decides.
        /// </summary>
        [Test]
        public async Task LoadAsync_WhenTheRegistryIsBackForTheSecondTry_LoadsThePackagesThen()
        {
            _packageManager.Files = "edited";
            _packageManager.OnLoad = () =>
            {
                if (_packageManager.LoadCount == 1)
                {
                    return new[] { "com.example.new: cannot be found" };
                }

                _packageManager.Loaded["com.example.new"] = FakePackageManager.Package("2.0.0");
                return Array.Empty<string>();
            };

            EditedPackagesLoadResult result = await _loader.LoadAsync(null, CancellationToken.None);

            Assert.That(_packageManager.OfflineLoads, Is.EqualTo(new[] { true, false }));
            Assert.That(result.PackagesNote, Does.Contain("added com.example.new 2.0.0"));
        }

        private async Task LoadInterruptedAsync(string warning)
        {
            try
            {
                await _loader.LoadAsync(warning, CancellationToken.None);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            Assert.Fail("the load must be interrupted");
        }
    }
}
