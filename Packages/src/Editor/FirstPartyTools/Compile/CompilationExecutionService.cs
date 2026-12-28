using System;
using System.Threading.Tasks;
using System.Threading;
using UnityEngine;

using io.github.hatayama.UnityCliLoop.Domain;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Compilation execution service
    /// Single function: Execute Unity project compilation
    /// Related classes: CompileController, CompileUseCase, CompileTool
    /// </summary>
    public class CompilationExecutionService
    {
        private readonly ICompileResultSessionRepository _compileResultSessionRepository;
        private readonly IPendingCompileSessionRepository _pendingCompileSessionRepository;

        public CompilationExecutionService(
            ICompileResultSessionRepository compileResultSessionRepository,
            IPendingCompileSessionRepository pendingCompileSessionRepository)
        {
            Debug.Assert(compileResultSessionRepository != null, "compileResultSessionRepository must not be null");
            Debug.Assert(pendingCompileSessionRepository != null, "pendingCompileSessionRepository must not be null");

            _compileResultSessionRepository = compileResultSessionRepository ??
                throw new ArgumentNullException(nameof(compileResultSessionRepository));
            _pendingCompileSessionRepository = pendingCompileSessionRepository ??
                throw new ArgumentNullException(nameof(pendingCompileSessionRepository));
        }

        /// <summary>
        /// Execute compilation asynchronously
        /// </summary>
        /// <param name="request">Compile request with force and delayed-result settings.</param>
        /// <param name="playModeStopWarning">Optional Warning to carry onto the shaped response when compile was requested during Play Mode.</param>
        /// <param name="reloadDiscardsState">True when the request started with state that only a domain reload discards, so the compile must reload even when no script changed.</param>
        /// <param name="packagesNote">What the recorded answer says about edited packages, or null.</param>
        /// <returns>Compilation result</returns>
        public async Task<CompileResult> ExecuteCompilationAsync(
            CompileSchema request,
            string playModeStopWarning,
            bool reloadDiscardsState,
            string packagesNote,
            CancellationToken ct)
        {
            if (request == null)
            {
                throw new System.ArgumentNullException(nameof(request));
            }

            using CompileController compileController = new(
                _compileResultSessionRepository,
                _pendingCompileSessionRepository);
            compileController.SetResultRecordingContext(CompileResultRecordingContext.Create(request, packagesNote));
            compileController.SetExternalSceneChangePolicy(request.ReloadExternalSceneChanges);
            return await compileController.TryCompileAsync(
                request.ForceRecompile,
                playModeStopWarning,
                reloadDiscardsState,
                ct).ConfigureAwait(false);
        }
    }
}
