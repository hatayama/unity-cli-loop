using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

using Mono.Cecil;
using Mono.Cecil.Cil;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Knows where the statements of the running code begin. Assemblies are read when they are first asked for, and kept
    /// until this is disposed.
    /// </summary>
    internal sealed class RunningCodeSymbols : IDisposable
    {
        private readonly ScriptFiles _files;
        private readonly Dictionary<Assembly, AssemblyDefinition> _definitions = new Dictionary<Assembly, AssemblyDefinition>();

        internal RunningCodeSymbols(ScriptFiles files)
        {
            _files = files;
        }

        /// <summary>
        /// Makes the code of a hot reload known. It only exists in memory.
        /// </summary>
        internal void Add(HotReloadShimFileLookup reload)
        {
            if (!_definitions.ContainsKey(reload.LoadedAssembly))
            {
                _definitions.Add(reload.LoadedAssembly, Read(reload.AssemblyBytes, reload.PdbBytes));
            }
        }

        /// <summary>
        /// Whether the source of the assembly's running code is known. It is not when the code is not from a script, or when
        /// a newer version of it is on disk.
        /// </summary>
        internal bool Cover(Assembly assembly)
        {
            return FindDefinition(assembly) != null;
        }

        /// <summary>
        /// Returns the statements of a method body in the order of its instructions. Empty when the code is not from a script,
        /// when a newer version of it is on disk, or when nothing is known about its source.
        /// </summary>
        internal IReadOnlyList<StatementStart> ReadStatements(MethodBase body)
        {
            MethodDefinition definition =
                FindDefinition(body.Module.Assembly)?.MainModule.LookupToken(body.MetadataToken) as MethodDefinition;
            if (definition == null || !definition.HasBody || !definition.DebugInformation.HasSequencePoints)
            {
                return Array.Empty<StatementStart>();
            }

            Dictionary<int, int> indexByOffset = definition.Body.Instructions
                .Select((instruction, index) => (instruction.Offset, index))
                .ToDictionary(pair => pair.Offset, pair => pair.index);
            return definition.DebugInformation.SequencePoints
                .Where(point => !point.IsHidden)
                .Select(point => new StatementStart(indexByOffset[point.Offset], point.StartLine, point.EndLine, point.Document))
                .OrderBy(statement => statement.InstructionIndex)
                .ToArray();
        }

        public void Dispose()
        {
            foreach (AssemblyDefinition definition in _definitions.Values)
            {
                definition?.Dispose();
            }

            _definitions.Clear();
        }

        private AssemblyDefinition FindDefinition(Assembly assembly)
        {
            if (_definitions.TryGetValue(assembly, out AssemblyDefinition known))
            {
                return known;
            }

            AssemblyDefinition definition = _files.IsCompiled(assembly) ? ReadCompiled(assembly) : null;
            _definitions.Add(assembly, definition);
            return definition;
        }

        // Returns null when Unity has not loaded the last compile yet, because the lines of that one do not fit.
        private AssemblyDefinition ReadCompiled(Assembly assembly)
        {
            string symbolPath = _files.GetSymbolPath(assembly);
            AssemblyDefinition definition = Read(
                File.ReadAllBytes(_files.GetAssemblyPath(assembly)),
                File.Exists(symbolPath) ? File.ReadAllBytes(symbolPath) : null);
            if (definition.MainModule.Mvid == assembly.ManifestModule.ModuleVersionId)
            {
                return definition;
            }

            definition.Dispose();
            return null;
        }

        private static AssemblyDefinition Read(byte[] assemblyBytes, byte[] symbolBytes)
        {
            bool hasSymbols = symbolBytes != null && symbolBytes.Length > 0;
            ReaderParameters parameters = new ReaderParameters { ReadSymbols = hasSymbols };
            if (hasSymbols)
            {
                parameters.SymbolReaderProvider = new PortablePdbReaderProvider();
                parameters.SymbolStream = new MemoryStream(symbolBytes, false);
            }

            return AssemblyDefinition.ReadAssembly(new MemoryStream(assemblyBytes, false), parameters);
        }
    }

    /// <summary>
    /// The place where a statement begins, in the instructions of its method and in the source.
    /// </summary>
    internal readonly struct StatementStart
    {
        internal int InstructionIndex { get; }
        internal int StartLine { get; }
        internal int EndLine { get; }
        internal Document Document { get; }

        /// <summary>Whether it comes from a package that Unity downloaded.</summary>
        internal bool IsInPackageCache => Document.Url.Replace('\\', '/').Contains("/PackageCache/");

        internal StatementStart(int instructionIndex, int startLine, int endLine, Document document)
        {
            InstructionIndex = instructionIndex;
            StartLine = startLine;
            EndLine = endLine;
            Document = document;
        }
    }
}
