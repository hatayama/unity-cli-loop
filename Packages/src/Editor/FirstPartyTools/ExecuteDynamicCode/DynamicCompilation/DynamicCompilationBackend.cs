using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor.Compilation;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Carries the result data produced by Dynamic Compilation Backend behavior.
    /// </summary>
    internal sealed class DynamicCompilationBackendResult
    {
        public CompilerMessage[] CompilerMessages { get; }

        public DynamicCompilationBackendKind BackendKind { get; }

        public DynamicCompilationBackendResult(
            CompilerMessage[] compilerMessages,
            DynamicCompilationBackendKind backendKind)
        {
            CompilerMessages = compilerMessages;
            BackendKind = backendKind;
        }
    }

    /// <summary>
    /// Provides Dynamic Compilation Backend behavior for Unity CLI Loop.
    /// </summary>
    internal sealed class DynamicCompilationBackend
    {
        public Task<DynamicCompilationBackendResult> CompileAsync(
            IReadOnlyList<string> sourcePaths,
            string dllPath,
            List<string> references,
            ExternalCompilerPaths externalCompilerPaths,
            RoslynCompilerOptions compilerOptions,
            CancellationToken ct,
            Action markBuildStarted,
            Action markBuildFinished,
            Action incrementBuildCount)
        {
            if (externalCompilerPaths != null)
            {
                return RoslynCompilerBackend.CompileMultipleSourcesAsync(
                    sourcePaths,
                    dllPath,
                    references,
                    externalCompilerPaths,
                    compilerOptions,
                    ct,
                    markBuildStarted,
                    markBuildFinished,
                    incrementBuildCount,
                    allowAssemblyBuilderFallback: true);
            }

            return AssemblyBuilderFallbackCompilerBackend.CompileAsync(
                sourcePaths,
                dllPath,
                references,
                ct,
                markBuildStarted,
                markBuildFinished,
                incrementBuildCount);
        }
    }
}
