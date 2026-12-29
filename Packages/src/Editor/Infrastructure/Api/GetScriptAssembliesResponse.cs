using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// Answers get-script-assemblies.
    /// </summary>
    public class GetScriptAssembliesResponse : UnityCliLoopToolResponse
    {
        /// <summary>
        /// The assemblies with at least one script that is not in Unity's package cache.
        /// </summary>
        public ScriptAssemblyInfo[] Assemblies { get; set; }

        /// <summary>
        /// The packages whose files the project can edit.
        /// </summary>
        public ScriptPackageInfo[] Packages { get; set; }

        /// <summary>
        /// The assembly that each script in RemovedScripts of the request belonged to, in the same order; empty for a
        /// path that belongs to none.
        /// </summary>
        public string[] RemovedScriptAssemblies { get; set; }
    }

    /// <summary>
    /// One package in a folder of its own.
    /// </summary>
    public sealed class ScriptPackageInfo
    {
        public string Name { get; set; }

        /// <summary>
        /// Absolute path of the folder, with forward slashes.
        /// </summary>
        public string Folder { get; set; }
    }

    /// <summary>
    /// One script assembly, as Unity compiles it for the Editor.
    /// </summary>
    public sealed class ScriptAssemblyInfo
    {
        public string Name { get; set; }

        /// <summary>
        /// Paths of its scripts, absolute or from the project root.
        /// </summary>
        public string[] Sources { get; set; }

        /// <summary>
        /// Names of the script assemblies whose types it can use.
        /// </summary>
        public string[] References { get; set; }

        /// <summary>
        /// Whether it uses the test framework, as every assembly with tests does.
        /// </summary>
        public bool HasTests { get; set; }

        /// <summary>
        /// Names of its outermost types that are, or contain, one whose objects scenes and assets can hold.
        /// </summary>
        public string[] AssetTypes { get; set; }
    }
}
