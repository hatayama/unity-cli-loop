using System;
using System.Collections.Generic;
using System.IO;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Everything one Roslyn compilation of hot-reload generated code needs: the sources to write,
    /// where the assembly goes, what it binds against, and whether the AssemblyBuilder fallback is
    /// acceptable for this caller.
    /// </summary>
    internal sealed class HotReloadRoslynCompileRequest
    {
        // Without it Mono copies short methods of the project into this code, which would go on with
        // the old body once such a method is edited. Mono only reads this constructor, with the
        // disabled optimizer as its second argument.
        private const string InliningOffSource = "[assembly: System.Diagnostics.Debuggable(false, true)]";

        /// <summary>
        /// The requested sources, followed by the one that keeps Mono from copying the methods this
        /// code calls into it.
        /// </summary>
        public IReadOnlyList<HotReloadRoslynCompileSource> Sources { get; }

        public string DllPath { get; }

        public IReadOnlyList<string> ReferencePaths { get; }

        public IReadOnlyList<string> DefineSymbols { get; }

        // Why per-request and not one policy for all hot-reload compiles: a shim may run through
        // the AssemblyBuilder fallback because it is discarded after the reload, while a retained
        // introduced-type artifact must be a real assembly on disk and has to refuse it.
        public bool AllowAssemblyBuilderFallback { get; }

        public HotReloadRoslynCompileRequest(
            IReadOnlyList<HotReloadRoslynCompileSource> sources,
            string dllPath,
            IReadOnlyList<string> referencePaths,
            IReadOnlyList<string> defineSymbols,
            bool allowAssemblyBuilderFallback)
        {
            if (sources == null || sources.Count == 0)
            {
                throw new ArgumentException("Compile sources must not be empty.", nameof(sources));
            }

            if (string.IsNullOrWhiteSpace(dllPath))
            {
                throw new ArgumentException("Dll path must not be empty.", nameof(dllPath));
            }

            Sources = CopySources(sources);
            DllPath = dllPath;
            ReferencePaths = CopyStrings(referencePaths);
            DefineSymbols = CopyStrings(defineSymbols);
            AllowAssemblyBuilderFallback = allowAssemblyBuilderFallback;
        }

        private static IReadOnlyList<HotReloadRoslynCompileSource> CopySources(
            IReadOnlyList<HotReloadRoslynCompileSource> sources)
        {
            List<HotReloadRoslynCompileSource> copied =
                new List<HotReloadRoslynCompileSource>(sources.Count);
            foreach (HotReloadRoslynCompileSource source in sources)
            {
                if (source == null)
                {
                    throw new ArgumentException("Compile sources must not contain null.", nameof(sources));
                }

                copied.Add(source);
            }

            // Beside the first source, because the compiler takes files of one directory only.
            copied.Add(new HotReloadRoslynCompileSource(
                Path.Combine(Path.GetDirectoryName(sources[0].Path), "HotReloadInliningOff.cs"),
                InliningOffSource));
            return copied.AsReadOnly();
        }

        private static IReadOnlyList<string> CopyStrings(IReadOnlyList<string> values)
        {
            return values == null
                ? Array.Empty<string>()
                : new List<string>(values).AsReadOnly();
        }
    }

    /// <summary>
    /// One source file of a compile request: where the compiler writes it and what it writes.
    /// </summary>
    internal sealed class HotReloadRoslynCompileSource
    {
        public string Path { get; }

        public string Text { get; }

        public HotReloadRoslynCompileSource(string path, string text)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("Source path must not be empty.", nameof(path));
            }

            if (string.IsNullOrEmpty(text))
            {
                throw new ArgumentException("Source text must not be empty.", nameof(text));
            }

            Path = path;
            Text = text;
        }
    }
}
