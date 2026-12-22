using System;
using System.Collections.Generic;
using System.IO;

using Mono.Cecil;
using Mono.Cecil.Cil;

using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Completes the skipped reasons that name compiled types with the files declaring them, read
    /// from the debug data of the compiled assembly the run targets.
    /// </summary>
    // Why on the Editor side: the worker only binds the compiled assembly as metadata and never
    // reads its PDB, while the reader needs a file it can pass to the next reload.
    internal sealed class TransformWorkerCompiledTypeFileCompleter
    {
        private readonly IHotReloadPackageRootCapture _packageRootCapture;

        internal TransformWorkerCompiledTypeFileCompleter(IHotReloadPackageRootCapture packageRootCapture)
        {
            Debug.Assert(packageRootCapture != null, "packageRootCapture must not be null.");
            _packageRootCapture = packageRootCapture;
        }

        internal void Complete(TransformWorkerInputDto input, TransformWorkerOutputDto output)
        {
            // Why the names first: placing a type reads the bodies of its methods, and reading every
            // type of a large assembly took seconds, while a run names only a few types.
            HashSet<string> typesToPlace = CollectTypesToPlace(output.skipped);
            Dictionary<string, List<string>> filesByType = null;
            foreach (TransformWorkerSkippedDto skipped in output.skipped)
            {
                // Why the whole detail chain: a member whose own body split is recorded as
                // unavailable, and a member reading it is skipped with that reason as its detail.
                for (TransformWorkerReasonDto reason = skipped?.reason; reason != null; reason = reason.detail)
                {
                    if (reason.typeMetadataNames == null)
                    {
                        continue;
                    }

                    // Why the worker's files win: a type with no method body, such as an enum,
                    // has no sequence point in the PDB, while the worker names the run's file that
                    // declares its source copy.
                    if (reason.declaringFiles != null)
                    {
                        reason.args = AppendPassTarget(reason.args, QuoteFiles(reason.declaringFiles));
                        continue;
                    }

                    // Why the roots are read here: the read below swallows InvalidOperationException,
                    // which would hide a run that never captured them.
                    filesByType ??= ReadDeclaringFiles(
                        input.targetTypesAssemblyPath,
                        _packageRootCapture.Current,
                        typesToPlace);
                    List<string> resolvedFiles = new List<string>();
                    List<string> targets = CollectPassTargets(reason.typeMetadataNames, filesByType, resolvedFiles);
                    reason.declaringFiles = resolvedFiles.ToArray();
                    reason.args = AppendPassTarget(reason.args, targets);
                }
            }
        }

        // The types named by the reasons that the loop in Complete looks up in the PDB: the whole
        // detail chain of every skipped row, except the reasons whose files the worker placed.
        private static HashSet<string> CollectTypesToPlace(TransformWorkerSkippedDto[] skippedRows)
        {
            HashSet<string> typeNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (TransformWorkerSkippedDto skipped in skippedRows)
            {
                for (TransformWorkerReasonDto reason = skipped?.reason; reason != null; reason = reason.detail)
                {
                    if (reason.typeMetadataNames == null || reason.declaringFiles != null)
                    {
                        continue;
                    }

                    typeNames.UnionWith(reason.typeMetadataNames);
                }
            }

            return typeNames;
        }

        // The quoted file of every type that resolved, and a phrase naming each type that did not.
        // The resolved files are also added, once each, to resolvedFiles.
        private static List<string> CollectPassTargets(
            string[] typeMetadataNames,
            Dictionary<string, List<string>> filesByType,
            List<string> resolvedFiles)
        {
            List<string> targets = new List<string>();
            foreach (string typeMetadataName in typeMetadataNames)
            {
                if (!filesByType.TryGetValue(typeMetadataName, out List<string> files) || files.Count == 0)
                {
                    targets.Add("the file that declares '" + typeMetadataName + "'");
                    continue;
                }

                foreach (string file in files)
                {
                    string quoted = "'" + file + "'";
                    if (!targets.Contains(quoted))
                    {
                        targets.Add(quoted);
                        resolvedFiles.Add(file);
                    }
                }
            }

            return targets;
        }

        private static List<string> QuoteFiles(string[] files)
        {
            List<string> targets = new List<string>();
            foreach (string file in files)
            {
                string quoted = "'" + file + "'";
                if (!targets.Contains(quoted))
                {
                    targets.Add(quoted);
                }
            }

            return targets;
        }

        private static string[] AppendPassTarget(string[] args, List<string> targets)
        {
            List<string> completed = new List<string>(args ?? Array.Empty<string>());
            completed.Add(string.Join(" and ", targets));
            return completed.ToArray();
        }

        // Keyed by the metadata name Cecil reports, which is the form the worker sends, so a nested
        // type needs no conversion here. Only the types in typeNames are read. A type is missing
        // when the assembly or its PDB is.
        private static Dictionary<string, List<string>> ReadDeclaringFiles(
            string dllPath,
            IReadOnlyList<ScriptPackageRoot> packageRoots,
            HashSet<string> typeNames)
        {
            Dictionary<string, List<string>> filesByType = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            string pdbPath = string.IsNullOrEmpty(dllPath) ? null : Path.ChangeExtension(dllPath, ".pdb");
            if (pdbPath == null || !File.Exists(dllPath) || !File.Exists(pdbPath))
            {
                return filesByType;
            }

            // Why not let a read failure escape: the files only sharpen a hint, and a row naming the
            // types alone still tells the reader what to pass, so the reload must not fail on it.
            try
            {
                ReadDocumentsInto(dllPath, pdbPath, packageRoots, typeNames, filesByType);
            }
            // InvalidOperationException covers Cecil's SymbolsNotMatchingException, thrown when the
            // PDB beside the assembly belongs to another build of it.
            catch (Exception exception) when (exception is IOException
                || exception is BadImageFormatException
                || exception is InvalidOperationException)
            {
                filesByType.Clear();
            }

            return filesByType;
        }

        private static void ReadDocumentsInto(
            string dllPath,
            string pdbPath,
            IReadOnlyList<ScriptPackageRoot> packageRoots,
            HashSet<string> typeNames,
            Dictionary<string, List<string>> filesByType)
        {
            using FileStream dllStream = File.Open(dllPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using FileStream pdbStream = File.Open(pdbPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            ReaderParameters readerParameters = new ReaderParameters
            {
                InMemory = true,
                ReadSymbols = true,
                SymbolReaderProvider = new PortablePdbReaderProvider(),
                SymbolStream = pdbStream
            };
            using AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(dllStream, readerParameters);
            foreach (TypeDefinition type in assembly.MainModule.GetTypes())
            {
                if (!typeNames.Contains(type.FullName))
                {
                    continue;
                }

                filesByType[type.FullName] = CollectDocumentPaths(type, packageRoots);
            }
        }

        private static List<string> CollectDocumentPaths(TypeDefinition type, IReadOnlyList<ScriptPackageRoot> packageRoots)
        {
            List<string> paths = new List<string>();
            foreach (MethodDefinition method in type.Methods)
            {
                if (!method.HasBody || method.DebugInformation == null || !method.DebugInformation.HasSequencePoints)
                {
                    continue;
                }

                foreach (SequencePoint sequencePoint in method.DebugInformation.SequencePoints)
                {
                    if (sequencePoint.IsHidden || sequencePoint.Document == null)
                    {
                        continue;
                    }

                    string path = ToProjectRelativePath(sequencePoint.Document.Url, packageRoots);
                    if (!paths.Contains(path))
                    {
                        paths.Add(path);
                    }
                }
            }

            return paths;
        }

        // Why the current directory: the Editor runs with the project root as its working
        // directory, and a rooted document path outside it is still worth showing as it is.
        // Why the package roots: the PDB records a package script by the folder behind it, as
        // ./Packages/<folder>/... for an embedded package, while a reload takes its asset path.
        private static string ToProjectRelativePath(string documentUrl, IReadOnlyList<ScriptPackageRoot> packageRoots)
        {
            return ScriptPathNormalizer.ToAssetPath(documentUrl, Directory.GetCurrentDirectory(), packageRoots);
        }
    }
}
