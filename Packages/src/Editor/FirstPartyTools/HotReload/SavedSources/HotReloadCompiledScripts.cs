using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using UnityCompilationAssembly = UnityEditor.Compilation.Assembly;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Which scripts the last compile read, which is what saved scripts are compared with. Read once
    /// per compile on the main thread and held as values, so that the comparison asks Unity nothing.
    /// </summary>
    internal sealed class HotReloadCompiledScripts
    {
        /// <param name="editableAssemblies">The assemblies hot reload can change, with where their snapshots are.</param>
        /// <param name="scriptsByAssembly">The project-relative scripts of every compiled assembly.</param>
        /// <param name="newScriptsWrittenFromUtcTicks">A script that is in none of them is a new one only when it was written at this time or later; an older one was there and was left out.</param>
        internal HotReloadCompiledScripts(
            IReadOnlyList<HotReloadSnapshotAssembly> editableAssemblies,
            IReadOnlyList<string[]> scriptsByAssembly,
            long newScriptsWrittenFromUtcTicks)
        {
            EditableAssemblies = editableAssemblies ?? throw new ArgumentNullException(nameof(editableAssemblies));
            ScriptsByAssembly = scriptsByAssembly ?? throw new ArgumentNullException(nameof(scriptsByAssembly));
            NewScriptsWrittenFromUtcTicks = newScriptsWrittenFromUtcTicks;
        }

        internal IReadOnlyList<HotReloadSnapshotAssembly> EditableAssemblies { get; }

        internal IReadOnlyList<string[]> ScriptsByAssembly { get; }

        internal long NewScriptsWrittenFromUtcTicks { get; }

        /// <summary>
        /// Describes the compile behind <paramref name="assemblies"/> with the rules the default file
        /// selection of hot-reload has. Main thread only.
        /// </summary>
        internal static HotReloadCompiledScripts Read(
            string projectRoot,
            IReadOnlyList<UnityCompilationAssembly> assemblies,
            HotReloadCompileStart compileStart)
        {
            CompiledAssemblyLayout layout = CompiledAssemblyLayout.Resolve(projectRoot);
            long latestDllWriteUtcTicks = assemblies
                .Select(assembly => File.GetLastWriteTimeUtc(layout.DllPath(assembly.name)).Ticks)
                .DefaultIfEmpty(DateTime.MinValue.Ticks)
                .Max();
            return new HotReloadCompiledScripts(
                HotReloadChangedFileAggregator.CollectSnapshotAssemblies(projectRoot, assemblies),
                assemblies.Select(assembly => assembly.sourceFiles).ToArray(),
                compileStart.SuspectWritesFrom(latestDllWriteUtcTicks));
        }
    }
}
