using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

using HarmonyLib;

using Mono.Cecil;

using UnityEditor.Compilation;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

using Stopwatch = System.Diagnostics.Stopwatch;

using UnityCompilationAssembly = UnityEditor.Compilation.Assembly;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Builds worker and shim-compile assembly reference lists, including publicized copies.
    /// </summary>
    internal static class HotReloadShimReferenceBuilder
    {
        internal static string[] BuildWorkerReferencePaths(
            string projectRoot,
            UnityCompilationAssembly compilationAssembly,
            HotReloadTypeHome targetHome)
        {
            Debug.Assert(!string.IsNullOrEmpty(projectRoot), "projectRoot must not be null or empty.");
            Debug.Assert(targetHome != null, "targetHome must not be null.");

            List<string> paths = new List<string>();
            if (compilationAssembly.allReferences != null)
            {
                foreach (string reference in compilationAssembly.allReferences)
                {
                    if (string.IsNullOrEmpty(reference))
                    {
                        continue;
                    }

                    // Why against the root: a Virtual Player's script assemblies are listed relative
                    // to its root (../../ScriptAssemblies), and its process need not run there.
                    string fullReference = Path.GetFullPath(Path.Combine(projectRoot, reference));
                    if (File.Exists(EditorFileSystemPath.GetFileSystemPath(fullReference)))
                    {
                        paths.Add(fullReference);
                    }
                }
            }

            string fullTarget = Path.GetFullPath(targetHome.DllPath);
            bool hasTarget = false;
            foreach (string path in paths)
            {
                if (string.Equals(path, fullTarget, StringComparison.OrdinalIgnoreCase))
                {
                    hasTarget = true;
                    break;
                }
            }

            if (!hasTarget)
            {
                paths.Add(fullTarget);
            }

            return paths.ToArray();
        }

        /// <summary>
        /// Collects the reference paths of the retained introduced-type assemblies a run may bind
        /// against, one path per record and never the same file twice. One place assembles them so
        /// every compilation of a run — the shim compile, its retries and the introduced-type
        /// compile — references exactly the assemblies the worker was told about.
        /// </summary>
        internal static List<string> CollectIntroducedTypeArtifactReferencePaths(
            TransformWorkerIntroducedTypeArtifactDto[] introducedTypeArtifacts)
        {
            List<string> paths = new List<string>();
            if (introducedTypeArtifacts == null)
            {
                return paths;
            }

            foreach (TransformWorkerIntroducedTypeArtifactDto artifact in introducedTypeArtifacts)
            {
                if (artifact == null || string.IsNullOrEmpty(artifact.referencePath))
                {
                    continue;
                }

                AppendIfMissingByFullPath(paths, Path.GetFullPath(artifact.referencePath));
            }

            return paths;
        }

        /// <summary>
        /// Adds the retained introduced-type assemblies to a reference list, keeping one entry per
        /// file so a compilation never holds the same assembly identity twice.
        /// </summary>
        internal static void AppendIntroducedTypeArtifactReferences(
            List<string> references,
            TransformWorkerIntroducedTypeArtifactDto[] introducedTypeArtifacts)
        {
            Debug.Assert(references != null, "references must not be null.");

            foreach (string path in CollectIntroducedTypeArtifactReferencePaths(introducedTypeArtifacts))
            {
                AppendIfMissingByFullPath(references, path);
            }
        }

        /// <summary>
        /// Adds a publicized copy of each retained introduced-type assembly to a reference list,
        /// keeping one entry per file so a compilation never holds the same assembly identity twice.
        /// </summary>
        /// <remarks>
        /// Why publicized and not the raw image: a shim compiled for an edited body of a type one
        /// of these assemblies holds reads that type's private members, and the shim is an assembly
        /// of its own. Why the artifact directories join the resolver search dirs: an artifact
        /// references its target assembly and the other artifacts of the domain, and Cecil has to
        /// resolve those while rewriting or the write fails with AssemblyResolutionException.
        /// </remarks>
        internal static void AppendPublicizedIntroducedTypeArtifactReferences(
            List<string> references,
            IReadOnlyList<HotReloadTypeHome> artifactHomes,
            IReadOnlyCollection<string> resolverSearchDirectories)
        {
            Debug.Assert(references != null, "references must not be null.");
            Debug.Assert(resolverSearchDirectories != null, "resolverSearchDirectories must not be null.");

            if (artifactHomes == null || artifactHomes.Count == 0)
            {
                return;
            }

            IReadOnlyCollection<string> searchDirectories = CollectArtifactSearchDirectories(
                artifactHomes,
                resolverSearchDirectories);
            foreach (HotReloadTypeHome artifactHome in artifactHomes)
            {
                if (artifactHome == null || !File.Exists(EditorFileSystemPath.GetFileSystemPath(artifactHome.DllPath)))
                {
                    continue;
                }

                AppendIfMissingByFullPath(
                    references,
                    ReferencePublicizer.GetOrCreatePublicizedCopy(artifactHome, searchDirectories));
            }
        }

        /// <summary>
        /// Resolves one home per introduced-type assembly the shim of this run may bind against:
        /// the artifacts this domain already retains, plus the artifact this run prepared.
        /// </summary>
        /// <remarks>
        /// Why the prepared artifact is handed in separately: nothing has activated it yet, so the
        /// domain resolves its name to a project assembly that does not exist, and a shim that
        /// cannot see the types this run is introducing fails to compile the bodies using them.
        /// </remarks>
        internal static List<HotReloadTypeHome> ResolveIntroducedTypeArtifactHomes(
            HotReloadDomain domain,
            string projectRoot,
            TransformWorkerIntroducedTypeArtifactDto[] introducedTypeArtifacts,
            HotReloadIntroducedTypeArtifact preparedArtifact)
        {
            Debug.Assert(domain != null, "domain must not be null.");
            Debug.Assert(!string.IsNullOrEmpty(projectRoot), "projectRoot must not be null or empty.");

            List<HotReloadTypeHome> homes = new List<HotReloadTypeHome>();
            AppendRetainedArtifactHomes(homes, domain, projectRoot, introducedTypeArtifacts);
            if (preparedArtifact != null)
            {
                homes.Add(
                    HotReloadTypeHome.RetainedArtifact(
                        new AssemblyName(preparedArtifact.AssemblyFullName).Name,
                        preparedArtifact.DllPath,
                        preparedArtifact.Assembly));
            }

            return homes;
        }

        private static void AppendRetainedArtifactHomes(
            List<HotReloadTypeHome> homes,
            HotReloadDomain domain,
            string projectRoot,
            TransformWorkerIntroducedTypeArtifactDto[] introducedTypeArtifacts)
        {
            if (introducedTypeArtifacts == null)
            {
                return;
            }

            foreach (TransformWorkerIntroducedTypeArtifactDto artifact in introducedTypeArtifacts)
            {
                HotReloadTypeHome home = ResolveRetainedArtifactHome(domain, projectRoot, artifact);
                if (home != null)
                {
                    homes.Add(home);
                }
            }
        }

        internal static HotReloadTypeHome ResolveRetainedArtifactHome(
            HotReloadDomain domain,
            string projectRoot,
            TransformWorkerIntroducedTypeArtifactDto artifact)
        {
            if (artifact == null || string.IsNullOrEmpty(artifact.assemblyFullName))
            {
                return null;
            }

            HotReloadTypeHome home = domain.ResolveTypeHome(
                projectRoot,
                new AssemblyName(artifact.assemblyFullName).Name);
            return home.Kind == HotReloadTypeHomeKind.RetainedArtifact ? home : null;
        }

        internal static IReadOnlyCollection<string> CollectArtifactSearchDirectories(
            IReadOnlyList<HotReloadTypeHome> artifactHomes,
            IReadOnlyCollection<string> resolverSearchDirectories)
        {
            HashSet<string> directories = new HashSet<string>(resolverSearchDirectories, StringComparer.Ordinal);
            foreach (HotReloadTypeHome artifactHome in artifactHomes)
            {
                if (artifactHome == null)
                {
                    continue;
                }

                string directory = Path.GetDirectoryName(Path.GetFullPath(artifactHome.DllPath));
                if (!string.IsNullOrEmpty(directory))
                {
                    directories.Add(directory);
                }
            }

            return directories;
        }

        // Why full path (not file name, as the optional shim assemblies use): the publicized copy
        // of an artifact is named after the assembly and its Mvid, so file names alone cannot tell
        // two artifacts of one run apart, and a raw image and its publicized copy would both pass
        // a file-name check while being the same assembly identity twice.
        internal static void AppendIfMissingByFullPath(List<string> references, string fullPath)
        {
            if (IndexOfFullPath(references, fullPath) >= 0)
            {
                return;
            }

            references.Add(fullPath);
        }

        /// <summary>
        /// Finds the first reference naming <paramref name="fullPath"/> under the full-path rule
        /// <see cref="AppendIfMissingByFullPath"/> deduplicates by, or -1 when none does.
        /// </summary>
        internal static int IndexOfFullPath(IReadOnlyList<string> references, string fullPath)
        {
            for (int index = 0; index < references.Count; index++)
            {
                string reference = references[index];
                if (string.IsNullOrEmpty(reference))
                {
                    continue;
                }

                if (string.Equals(
                    Path.GetFullPath(reference),
                    fullPath,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return index;
                }
            }

            return -1;
        }

        internal static bool NeedsHarmonyReference(TransformWorkerOutputDto output)
        {
            return HasDelegationEntry(output.entries) || output.hasAccessorDelegates;
        }

        internal static bool NeedsAddedFieldStoreReference(TransformWorkerOutputDto output)
        {
            Debug.Assert(output != null, "output must not be null.");
            return output.hasAddedFieldRewrites;
        }

        /// <summary>
        /// Appends Harmony and/or the added-field store assembly when the worker output needs them.
        /// Visible to tests so injection can be asserted without running CompilationPipeline.
        /// </summary>
        internal static void AppendOptionalShimAssemblyReferences(
            List<string> references,
            bool includeHarmonyReference,
            bool includeAddedFieldStoreReference)
        {
            Debug.Assert(references != null, "references must not be null.");

            if (includeHarmonyReference)
            {
                AppendIfMissingByFileName(references, typeof(Harmony).Assembly.Location);
            }

            if (includeAddedFieldStoreReference)
            {
                AppendIfMissingByFileName(
                    references,
                    typeof(HotReloadAddedFieldStore).Assembly.Location);
            }
        }

        // Why filename (not full path): ToolContracts lives under ScriptAssemblies and is
        // publicized, so the list may already hold a publicized copy while Location is the raw
        // DLL. Adding both is CS1703. Harmony is a plugin outside ScriptAssemblies, so this
        // collision does not arise there, but the same skip is still correct.
        private static void AppendIfMissingByFileName(List<string> references, string assemblyPath)
        {
            Debug.Assert(!string.IsNullOrEmpty(assemblyPath), "assemblyPath must not be empty.");
            string fileName = Path.GetFileName(assemblyPath);
            for (int index = 0; index < references.Count; index++)
            {
                if (string.Equals(
                    Path.GetFileName(references[index]),
                    fileName,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            references.Add(assemblyPath);
        }

        private static bool HasDelegationEntry(TransformWorkerEntryDto[] entries)
        {
            if (entries == null)
            {
                return false;
            }

            foreach (TransformWorkerEntryDto entry in entries)
            {
                if (entry.patchKind == HotReloadConstants.PatchKindDelegation)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Result of <see cref="TryBuildShimReferencePaths"/>. Exactly one of
        /// <see cref="References"/> or <see cref="ErrorMessage"/> is set.
        /// </summary>
        internal sealed class ShimReferencePathsResult
        {
            public List<string> References { get; }
            public string ErrorMessage { get; }

            public ShimReferencePathsResult(List<string> references, string errorMessage)
            {
                References = references;
                ErrorMessage = errorMessage;
            }
        }

        /// <summary>
        /// Builds shim compile references, converting Cecil assembly-resolution failures into an
        /// error message instead of letting them escape as UNITY_RPC_ERROR.
        /// </summary>
        internal static ShimReferencePathsResult TryBuildShimReferencePaths(
            UnityCompilationAssembly compilationAssembly,
            HotReloadTypeHome targetHome,
            bool includeHarmonyReference,
            bool includeAddedFieldStoreReference,
            IReadOnlyList<HotReloadTypeHome> introducedTypeArtifactHomes)
        {
            Debug.Assert(targetHome != null, "targetHome must not be null.");

            // Why catch only AssemblyResolutionException: publicize fails when Cecil cannot
            // resolve engine/netstandard types during Write; that is a per-file hot-reload
            // outcome, not an internal tool crash. Other exceptions must still Fail Fast.
            try
            {
                return new ShimReferencePathsResult(
                    BuildShimReferencePaths(
                        compilationAssembly,
                        targetHome,
                        includeHarmonyReference,
                        includeAddedFieldStoreReference,
                        introducedTypeArtifactHomes),
                    null);
            }
            catch (AssemblyResolutionException resolutionException)
            {
                return new ShimReferencePathsResult(
                    null,
                    "Publicizing referenced assemblies failed: " + resolutionException.Message
                    + " Hot reload could not build shim references for this file.");
            }
        }

        /// <summary>
        /// Publicize ScriptAssemblies references and retained introduced-type artifacts; leave
        /// engine/system DLLs untouched. Never include the original (non-publicized) target
        /// assembly or the raw image of an artifact. Harmony is added when the worker
        /// emitted a delegation entry or accessor delegates (addedMethod entries can need them).
        /// The added-field store assembly is added when the worker rewrote added-field accesses.
        /// </summary>
        private static List<string> BuildShimReferencePaths(
            UnityCompilationAssembly compilationAssembly,
            HotReloadTypeHome targetHome,
            bool includeHarmonyReference,
            bool includeAddedFieldStoreReference,
            IReadOnlyList<HotReloadTypeHome> introducedTypeArtifactHomes)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string scriptAssembliesDirectory = CompiledAssemblyLayout.Resolve(projectRoot).CompiledAssembliesDirectory;

            // Derive Cecil search dirs from Unity's actual compile references so publicize
            // resolves netstandard/engine modules without hardcoding Editor Contents layouts.
            // Referenced assemblies count transitively: Cecil may need a DLL only they list.
            Stopwatch watch = Stopwatch.StartNew();
            IReadOnlyCollection<string> resolverSearchDirectories =
                HotReloadResolverSearchDirectories.Collect(projectRoot, compilationAssembly);
            ShimReferencesTiming timing = new ShimReferencesTiming { ResolverDirectoriesMs = watch.ElapsedMilliseconds };

            watch.Restart();
            List<string> references = new List<string>();
            string publicizedTarget = ReferencePublicizer.GetOrCreatePublicizedCopy(
                targetHome,
                resolverSearchDirectories);
            references.Add(publicizedTarget);
            timing.TargetCopyMs = watch.ElapsedMilliseconds;

            AppendOptionalShimAssemblyReferences(
                references,
                includeHarmonyReference,
                includeAddedFieldStoreReference);
            // Why here: the shim binds against the retained types the worker bound against, and a
            // shim that cannot see them fails to compile the bodies that use them.
            watch.Restart();
            AppendPublicizedIntroducedTypeArtifactReferences(
                references,
                introducedTypeArtifactHomes,
                resolverSearchDirectories);
            timing.ArtifactCopiesMs = watch.ElapsedMilliseconds;

            if (compilationAssembly.allReferences == null)
            {
                LogReferencesTiming(timing);
                return references;
            }

            watch.Restart();

            string fullTarget = Path.GetFullPath(targetHome.DllPath);
            // The name another assembly's InternalsVisibleTo grant names the edited assembly by.
            string shimTargetAssemblyName = Path.GetFileNameWithoutExtension(fullTarget);
            foreach (ShimCompileReference entry in ClassifyCompileReferences(
                         compilationAssembly.allReferences,
                         projectRoot,
                         fullTarget,
                         scriptAssembliesDirectory))
            {
                // A rewritten copy of a project assembly the shim may need non-public members of.
                // Unless the reference grants its internals to the edited assembly, the copy keeps
                // the reference's internal types and its private and internal members as they are
                // and publicizes its protected ones, so the shim compile sees what the edited
                // assembly's own compile saw.
                string shimReference = entry.UsesRewrittenCopy
                    ? ReferencePublicizer.GetOrCreateShimReferenceCopy(
                        HotReloadTypeHome.ScriptAssemblies(
                            Path.GetFileNameWithoutExtension(entry.FullPath),
                            entry.FullPath),
                        resolverSearchDirectories,
                        shimTargetAssemblyName)
                    : entry.FullPath;
                references.Add(shimReference);
                timing.ReferenceCount++;
                if (!string.Equals(shimReference, entry.FullPath, StringComparison.Ordinal))
                {
                    timing.CopiedReferenceCount++;
                }
            }

            timing.ReferenceCopiesMs = watch.ElapsedMilliseconds;
            LogReferencesTiming(timing);
            return references;
        }

        private static void LogReferencesTiming(ShimReferencesTiming timing)
        {
            VibeLogger.LogInfo(
                HotReloadConstants.VibeLogShimReferencesTiming,
                "Hot reload shim reference paths timing.",
                new
                {
                    resolverDirectoriesMs = timing.ResolverDirectoriesMs,
                    targetCopyMs = timing.TargetCopyMs,
                    artifactCopiesMs = timing.ArtifactCopiesMs,
                    referenceCopiesMs = timing.ReferenceCopiesMs,
                    referenceCount = timing.ReferenceCount,
                    copiedReferenceCount = timing.CopiedReferenceCount
                });
        }

        /// <summary>
        /// Where one build of the shim reference paths spent its time, and how many project
        /// references it handed to the publicizer and got a copy back for.
        /// </summary>
        private sealed class ShimReferencesTiming
        {
            public long ResolverDirectoriesMs;
            public long TargetCopyMs;
            public long ArtifactCopiesMs;
            public long ReferenceCopiesMs;
            public int ReferenceCount;
            public int CopiedReferenceCount;
        }

        /// <summary>
        /// The compile references a shim compile of the assembly at fullTargetDllPath binds, in
        /// Unity's order: empty entries, missing files and the target itself are left out; a
        /// project assembly under the compiled-assemblies directory whose name may be publicized
        /// is marked to be bound through a rewritten copy; every other reference is bound as it is.
        /// Any thread.
        /// </summary>
        internal static List<ShimCompileReference> ClassifyCompileReferences(
            IReadOnlyList<string> allReferences,
            string projectRoot,
            string fullTargetDllPath,
            string scriptAssembliesDirectory)
        {
            List<ShimCompileReference> classified = new List<ShimCompileReference>();
            foreach (string reference in allReferences)
            {
                if (string.IsNullOrEmpty(reference))
                {
                    continue;
                }

                // Resolved against the root for the same reason as in BuildWorkerReferencePaths.
                string fullReference = Path.GetFullPath(Path.Combine(projectRoot, reference));
                if (!File.Exists(EditorFileSystemPath.GetFileSystemPath(fullReference)))
                {
                    continue;
                }
                if (string.Equals(fullReference, fullTargetDllPath, StringComparison.OrdinalIgnoreCase))
                {
                    // Replaced by the publicized copy of the target.
                    continue;
                }

                string referenceFileName = Path.GetFileNameWithoutExtension(fullReference);
                bool usesRewrittenCopy = IsUnderDirectory(fullReference, scriptAssembliesDirectory)
                    && HotReloadConstants.IsPublicizableProjectAssemblyFileName(referenceFileName);
                classified.Add(new ShimCompileReference(fullReference, usesRewrittenCopy));
            }

            return classified;
        }

        private static bool IsUnderDirectory(string fullPath, string directoryPath)
        {
            string normalizedPath = fullPath.Replace('\\', '/');
            string normalizedDirectory = directoryPath.Replace('\\', '/');
            StringComparison comparison = Application.platform == RuntimePlatform.WindowsEditor
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            return normalizedPath.StartsWith(normalizedDirectory + "/", comparison);
        }
    }
}
