using System;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor.Compilation;

using io.github.hatayama.UnityCliLoop.Domain;
using io.github.hatayama.UnityCliLoop.FirstPartyTools;
using io.github.hatayama.UnityCliLoop.Infrastructure;
using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Tests.Editor
{
    /// <summary>
    /// Tests what compile does and answers when the package files on disk are not the ones Unity has loaded.
    /// </summary>
    [TestFixture]
    public sealed class CompileUseCaseEditedPackagesTests
    {
        private const string RequestId = "compile_edited_packages";
        private UnityCliLoopEditorSessionStateSnapshot _originalSnapshot;
        private UnityCliLoopCompileResultSessionRepository _results;
        private UnityCliLoopPendingCompileSessionRepository _pending;
        private FakePackageManager _packageManager;
        private CompileUseCase _useCase;
        private int _compileCount;
        private string _recordedPackagesNote;

        [SetUp]
        public void SetUp()
        {
            _originalSnapshot = UnityCliLoopEditorSessionStateTestFactory.CaptureSnapshot();
            UnityCliLoopEditorSessionStateTestFactory.ClearAll();
            _results = UnityCliLoopEditorSessionStateTestFactory.CreateCompileResultSessionRepository();
            _pending = UnityCliLoopEditorSessionStateTestFactory.CreatePendingCompileSessionRepository();
            _packageManager = new FakePackageManager { Files = "original" };
            EditedPackagesLoader loader = new(_packageManager, new InMemoryEditedPackagesStateStore());
            loader.RememberFilesLoadedAtEditorStart();
            _compileCount = 0;
            _recordedPackagesNote = null;
            _useCase = new CompileUseCase(
                new UnityCliLoopCompileSessionLifecycleService(
                    UnityCliLoopEditorSessionStateTestFactory.CreateSessionFlagsRepository(),
                    _results,
                    _pending),
                _results,
                _pending);
            _useCase.SetPlayModePreparationForTesting(() => PreparationResult.Proceed());
            _useCase.SetCompilationStateValidationForTesting(() => ValidationResult.Success());
            _useCase.SetPlayModeStopWarningInputsForTesting(false, 0, 0, 0);
            _useCase.SetEditedPackagesLoadingForTesting(loader, reloadExternalSceneChanges => true);
            _useCase.SetCompilationExecutionForTesting(
                (compileRequest, playModeStopWarning, reloadDiscardsState, packagesNote, ct) =>
                {
                    _compileCount++;
                    _recordedPackagesNote = packagesNote;
                    return Task.FromResult(CreateSuccessfulCompileResult());
                });
        }

        [TearDown]
        public void TearDown()
        {
            _originalSnapshot.Restore();
        }

        /// <summary>
        /// Verifies a compile with unchanged package files asks nothing of the Package Manager and says nothing
        /// about packages.
        /// </summary>
        [Test]
        public async Task CompileAsync_WhenNoPackageWasEdited_DoesNoPackageWork()
        {
            CompileResponse response = await CompileAsync(waitForDomainReload: true);

            Assert.That(response.Success, Is.True);
            Assert.That(response.Message, Is.Null);
            Assert.That(_packageManager.LoadCount, Is.Zero);
        }

        /// <summary>
        /// Verifies edited packages are loaded before the compile starts, and that both the returned answer and
        /// the one recorded for the CLI name them.
        /// </summary>
        [Test]
        public async Task CompileAsync_WhenAPackageWasAdded_LoadsItBeforeCompilingAndNamesIt()
        {
            int compileCountAtLoad = -1;
            bool wasMarkedAsLoading = false;
            _packageManager.Files = "edited";
            _packageManager.OnLoad = () =>
            {
                compileCountAtLoad = _compileCount;
                wasMarkedAsLoading = _pending.GetPendingCompileRequestForRequestId(RequestId).IsLoadingPackages;
                _packageManager.Loaded["com.example.new"] = FakePackageManager.Package("2.0.0");
                return Array.Empty<string>();
            };

            CompileResponse response = await CompileAsync(waitForDomainReload: true);

            const string expected = "Packages loaded before this compile: added com.example.new 2.0.0.";
            Assert.That(compileCountAtLoad, Is.Zero);
            Assert.That(_compileCount, Is.EqualTo(1));
            Assert.That(response.Message, Is.EqualTo(expected));
            Assert.That(_recordedPackagesNote, Is.EqualTo(expected));
            Assert.That(wasMarkedAsLoading, Is.True);
            Assert.That(_pending.GetPendingCompileRequestForRequestId(RequestId).IsLoadingPackages, Is.False);
        }

        /// <summary>
        /// Verifies packages Unity cannot load fail the compile with their own code and Unity's reason, without
        /// compiling the project against the packages loaded before.
        /// </summary>
        [Test]
        public async Task CompileAsync_WhenAPackageCannotBeLoaded_FailsWithUnitysReasonAndDoesNotCompile()
        {
            _packageManager.Files = "edited";
            _packageManager.OnLoad = () => new[] { "com.example.nope: cannot be found" };

            CompileResponse response = await CompileAsync(waitForDomainReload: true);

            Assert.That(_compileCount, Is.Zero);
            Assert.That(response.Success, Is.False);
            Assert.That(response.ErrorCode, Is.EqualTo("COMPILE_PACKAGES_NOT_LOADED"));
            Assert.That(response.Errors[0].Message, Is.EqualTo("com.example.nope: cannot be found"));
            JObject stored = JObject.Parse(_results.GetCompileResult(RequestId).ResultJson);
            Assert.That(stored["ErrorCode"].Value<string>(), Is.EqualTo("COMPILE_PACKAGES_NOT_LOADED"));
        }

        /// <summary>
        /// Verifies a package load whose script compilation Unity did not start ends in the same answer as a
        /// compile Unity did not start, which the status report hands over although Unity still holds the
        /// compilation.
        /// </summary>
        [Test]
        public async Task CompileAsync_WhenUnityDoesNotStartTheCompileOfTheLoad_AnswersCompileNotStarted()
        {
            _packageManager.Files = "edited";
            _packageManager.CompileNotStarted = CompileStartPendingDiagnostics.Capture(60000);

            CompileResponse response = await CompileAsync(waitForDomainReload: true);

            Assert.That(_compileCount, Is.Zero);
            Assert.That(response.ErrorCode, Is.EqualTo("COMPILE_NOT_STARTED"));
            Assert.That(response.Details["PendingSeconds"], Is.EqualTo(60d));
            JObject stored = JObject.Parse(_results.GetCompileResult(RequestId).ResultJson);
            Assert.That(stored["ErrorCode"].Value<string>(), Is.EqualTo("COMPILE_NOT_STARTED"));
        }

        /// <summary>
        /// Verifies a cancelled load no longer counts as loading, while one that a domain reload cancelled keeps
        /// that state for the status report after the reload.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public async Task CompileAsync_WhenTheLoadIsCancelled_KeepsTheLoadingStateOnlyForAReload(bool isReload)
        {
            _packageManager.Files = "edited";
            _packageManager.OnLoad = () =>
            {
                if (isReload)
                {
                    _pending.MarkPendingCompileRequestReloadObserved();
                }

                throw new OperationCanceledException();
            };
            bool isCancelled = false;

            try
            {
                await CompileAsync(waitForDomainReload: true);
            }
            catch (OperationCanceledException)
            {
                isCancelled = true;
            }

            Assert.That(isCancelled, Is.True);
            Assert.That(
                _pending.GetPendingCompileRequestForRequestId(RequestId).IsLoadingPackages,
                Is.EqualTo(isReload));
        }

        /// <summary>
        /// Verifies a compile that does not wait for the domain reload leaves the packages alone and says that its
        /// result does not include them.
        /// </summary>
        [Test]
        public async Task CompileAsync_WhenNotWaitingForTheReload_CompilesWithTheLoadedPackagesAndSaysSo()
        {
            _packageManager.Files = "edited";

            CompileResponse response = await CompileAsync(waitForDomainReload: false);

            Assert.That(_packageManager.LoadCount, Is.Zero);
            Assert.That(_compileCount, Is.EqualTo(1));
            Assert.That(response.Message, Does.Contain("Unity has not loaded the packages"));
        }

        /// <summary>
        /// Verifies packages are not loaded when the compile must stop for externally changed Scenes: loading
        /// refreshes assets, which the caller asked not to happen in that case.
        /// </summary>
        [Test]
        public async Task CompileAsync_WhenExternalSceneChangesStopTheCompile_DoesNotLoadPackages()
        {
            EditedPackagesLoader loader = new(_packageManager, new InMemoryEditedPackagesStateStore());
            _useCase.SetEditedPackagesLoadingForTesting(loader, reloadExternalSceneChanges => false);

            await CompileAsync(waitForDomainReload: true);

            Assert.That(_packageManager.LoadCount, Is.Zero);
        }

        private Task<CompileResponse> CompileAsync(bool waitForDomainReload)
        {
            return _useCase.CompileAsync(
                new CompileSchema { WaitForDomainReload = waitForDomainReload, RequestId = RequestId },
                CancellationToken.None);
        }

        private static CompileResult CreateSuccessfulCompileResult()
        {
            return new CompileResult(
                success: true,
                errorCount: 0,
                warningCount: 0,
                completedAt: DateTime.Now,
                messages: Array.Empty<CompilerMessage>(),
                errors: Array.Empty<CompilerMessage>(),
                warnings: Array.Empty<CompilerMessage>());
        }
    }
}
