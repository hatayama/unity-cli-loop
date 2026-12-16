using Mono.Cecil;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads the module version id (MVID) that identifies one build of a compiled assembly.
    /// </summary>
    internal static class HotReloadAssemblyMvid
    {
        internal static string Read(string dllPath)
        {
            // Why deferred and not in memory: the MVID sits in the metadata header, and copying the
            // whole file first allocated a buffer as large as the assembly on every read.
            ReaderParameters headerOnly = new ReaderParameters { ReadingMode = ReadingMode.Deferred };
            using ModuleDefinition module = ModuleDefinition.ReadModule(dllPath, headerOnly);
            return module.Mvid.ToString("N");
        }
    }
}
