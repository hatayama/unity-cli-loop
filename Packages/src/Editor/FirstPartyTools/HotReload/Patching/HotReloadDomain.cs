using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

using UnityEngine;

using io.github.hatayama.UnityCliLoop.ToolContracts;

using Assembly = System.Reflection.Assembly;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The hot-reload state of one Unity domain: every file generation currently applied, and the
    /// source hash each file was last applied from (<see cref="AppliedSources"/>). It is the only
    /// way in to a file generation.
    /// </summary>
    /// <remarks>
    /// Why nothing here is persisted: a Domain Reload drops the Harmony patches and the shim
    /// assemblies at the same time, so a hash that survived it would short-circuit a reload whose
    /// patches are already gone.
    /// </remarks>
    internal sealed class HotReloadDomain : IDisposable
    {
        private readonly Dictionary<string, HotReloadFileGeneration> _generationsByPath =
            new Dictionary<string, HotReloadFileGeneration>(StringComparer.Ordinal);

        // The identity keys of the serialized added fields the last run left active. Why the whole
        // active set and not an append-only history: a field that stops being active (removed,
        // attribute dropped, file reverted) is new again when it comes back, and the reader
        // should hear about it.
        private readonly HashSet<string> _reportedSerializedAddedFields =
            new HashSet<string>(StringComparer.Ordinal);

        internal HotReloadDomain(
            HotReloadIntroducedTypeRegistry introducedTypes,
            HotReloadIntroducedTypeAssemblyResolver introducedTypeResolver)
        {
            Debug.Assert(introducedTypes != null, "introducedTypes must not be null.");
            Debug.Assert(introducedTypeResolver != null, "introducedTypeResolver must not be null.");

            IntroducedTypes = introducedTypes;
            IntroducedTypeResolver = introducedTypeResolver;
        }

        /// <summary>
        /// The types this domain introduced. Their lifetime is the Unity domain's, not a
        /// generation's: a revert cannot drop a type whose identity is already bound.
        /// </summary>
        internal HotReloadIntroducedTypeRegistry IntroducedTypes { get; }

        /// <summary>Answers binds for the artifact assemblies the introduced types live in.</summary>
        internal HotReloadIntroducedTypeAssemblyResolver IntroducedTypeResolver { get; }

        /// <summary>The values of the added fields the shims of this domain read and write.</summary>
        internal HotReloadAddedFieldValues AddedFieldValues { get; } = new HotReloadAddedFieldValues();

        /// <summary>How many times each patched body of this domain has run.</summary>
        internal HotReloadInvocationCounts Invocations { get; } = new HotReloadInvocationCounts();

        /// <summary>
        /// The unchanged files earlier reloads were given beside what they applied. Kept across a
        /// revert-all and restored across a Domain Reload from SessionState, unlike every other
        /// store here, because the next reload of those patches needs them exactly as much.
        /// </summary>
        internal HotReloadCompanionSourceLedger CompanionSources { get; } = new HotReloadCompanionSourceLedger();

        /// <summary>The source each file was last applied from; emptied by a revert-all.</summary>
        internal HotReloadAppliedSourceLedger AppliedSources { get; } = new HotReloadAppliedSourceLedger();

        internal HotReloadDisplayedRemovedMemberLedger DisplayedRemovedMembers { get; } =
            new HotReloadDisplayedRemovedMemberLedger();

        /// <summary>
        /// Where the types of <paramref name="assemblyName"/> live for this domain: the artifact
        /// this domain retains when the name belongs to one, and the project's compiled assembly
        /// otherwise.
        /// </summary>
        /// <remarks>
        /// Why the domain answers: only it knows which artifact assemblies this domain still
        /// holds, and an artifact is not discoverable by simple name in the AppDomain. The
        /// artifact branch is the entry point for patching an introduced type itself; today's
        /// callers always name a project assembly and take the ScriptAssemblies branch.
        /// </remarks>
        internal HotReloadTypeHome ResolveTypeHome(string projectRoot, string assemblyName)
        {
            Debug.Assert(!string.IsNullOrEmpty(projectRoot), "projectRoot must not be null or empty.");
            Debug.Assert(!string.IsNullOrEmpty(assemblyName), "assemblyName must not be null or empty.");

            if (IntroducedTypes.TryFindActiveArtifactByAssemblyName(
                    assemblyName,
                    out HotReloadIntroducedTypeArtifact artifact))
            {
                return HotReloadTypeHome.RetainedArtifact(assemblyName, artifact.DllPath, artifact.Assembly);
            }

            return HotReloadTypeHome.ScriptAssembliesUnderProject(projectRoot, assemblyName);
        }

        /// <summary>
        /// Stops this domain's resolver from answering binds. The generations are not reverted
        /// here: Harmony patches are removed through the patcher, which owns that side.
        /// </summary>
        public void Dispose()
        {
            IntroducedTypeResolver.Dispose();
        }

        /// <summary>
        /// Starts a new shim generation for one file, replacing whatever the previous apply left.
        /// </summary>
        internal HotReloadFileGeneration BeginGeneration(
            string projectRelativePath,
            byte[] assemblyBytes,
            byte[] pdbBytes,
            Assembly loadedAssembly,
            string shimSourcePath,
            string shimSourceContentSha256)
        {
            HotReloadFileGeneration generation = GetOrCreateGeneration(projectRelativePath);
            generation.BeginShimGeneration(
                assemblyBytes, pdbBytes, loadedAssembly, shimSourcePath, shimSourceContentSha256);
            generation.BeginAddedMemberGeneration();
            return generation;
        }

        /// <summary>
        /// Starts a new added-member generation for one file, leaving its shim generation alone.
        /// </summary>
        /// <remarks>
        /// Why not BeginGeneration: a file that contributed no body to the shim assembly has no
        /// bytes to register a shim generation with. Only the added-member side has stale rows to
        /// drop, so this is the one write that must not move the two sides together.
        /// </remarks>
        internal HotReloadFileGeneration BeginAddedMemberOnlyGeneration(string projectRelativePath)
        {
            HotReloadFileGeneration generation = GetOrCreateGeneration(projectRelativePath);
            generation.BeginAddedMemberGeneration();
            return generation;
        }

        private HotReloadFileGeneration GetOrCreateGeneration(string projectRelativePath)
        {
            Debug.Assert(!string.IsNullOrEmpty(projectRelativePath), "projectRelativePath must not be empty.");

            if (_generationsByPath.TryGetValue(projectRelativePath, out HotReloadFileGeneration generation))
            {
                return generation;
            }

            generation = new HotReloadFileGeneration(projectRelativePath);
            _generationsByPath[projectRelativePath] = generation;
            return generation;
        }

        /// <summary>The generation of exactly this project-relative path, or null when there is none.</summary>
        internal HotReloadFileGeneration FindGeneration(string projectRelativePath)
        {
            if (string.IsNullOrEmpty(projectRelativePath))
            {
                return null;
            }

            return _generationsByPath.TryGetValue(projectRelativePath, out HotReloadFileGeneration generation)
                ? generation
                : null;
        }

        /// <summary>
        /// Whether the file that declared an added member was applied with other content since the body
        /// that calls it was.
        /// </summary>
        internal bool IsFromEarlierContent(HotReloadCalledAddedMember callee)
        {
            HotReloadFileGeneration generation = FindGeneration(callee.DeclaringFilePath);
            return generation != null && generation.HasShimSourceChangedFrom(callee.DeclaringContentSha256);
        }

        /// <summary>
        /// The generation a caller outside the apply pipeline means by this path, which may be
        /// absolute or spelled with the other separator. Null when no generation matches, or when
        /// more than one does.
        /// </summary>
        internal HotReloadFileGeneration FindGenerationForRequestedPath(string requestedPath)
        {
            if (string.IsNullOrEmpty(requestedPath))
            {
                return null;
            }

            string normalizedRequest = HotReloadSourcePathNormalizer.ToForwardSlashes(requestedPath);
            StringComparison comparison = Path.DirectorySeparatorChar == '\\'
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;

            // Why exact-first: Dictionary enumeration order is non-deterministic; prefer a unique
            // Ordinal(/IgnoreCase) key match before any suffix match.
            foreach (KeyValuePair<string, HotReloadFileGeneration> pair in _generationsByPath)
            {
                if (string.Equals(normalizedRequest, pair.Value.NormalizedPath, comparison))
                {
                    return pair.Value;
                }
            }

            HotReloadFileGeneration suffixMatch = null;
            int suffixMatchCount = 0;
            foreach (KeyValuePair<string, HotReloadFileGeneration> pair in _generationsByPath)
            {
                if (!HotReloadSourcePathNormalizer.PathsReferToSameFile(requestedPath, pair.Key))
                {
                    continue;
                }

                suffixMatchCount++;
                suffixMatch = pair.Value;
                if (suffixMatchCount > 1)
                {
                    // Why null on ambiguity: same fail-closed rule as FindEntryForError — guessing
                    // among multiple suffix hits is worse than no lookup.
                    return null;
                }
            }

            return suffixMatchCount == 1 ? suffixMatch : null;
        }

        /// <summary>
        /// The generation holding a pending or live patch of this method, or null when none does.
        /// </summary>
        internal HotReloadFileGeneration FindGenerationForMethod(MethodBase method)
        {
            if (method == null)
            {
                return null;
            }

            foreach (KeyValuePair<string, HotReloadFileGeneration> pair in _generationsByPath)
            {
                if (pair.Value.HasPatch(method))
                {
                    return pair.Value;
                }
            }

            return null;
        }

        /// <summary>Every file generation this domain currently holds.</summary>
        internal IReadOnlyList<HotReloadFileGeneration> ListGenerations()
        {
            return new List<HotReloadFileGeneration>(_generationsByPath.Values);
        }

        internal IReadOnlyList<string> ListActiveFilePaths()
        {
            List<string> paths = new List<string>();
            foreach (KeyValuePair<string, HotReloadFileGeneration> pair in _generationsByPath)
            {
                if (pair.Value.ActivePatchCount > 0)
                {
                    paths.Add(pair.Key);
                }
            }

            return paths;
        }

        // Why added fields count here but not in AddedMemberCount: a field lives only in its file's
        // edited source, so a later reload that reads it needs the file back, while the active
        // change counts behind --status and the Auto Refresh hold track methods only.
        internal IReadOnlyList<string> ListPathsWithActiveAddedMembers()
        {
            List<string> paths = new List<string>();
            foreach (KeyValuePair<string, HotReloadFileGeneration> pair in _generationsByPath)
            {
                if (pair.Value.AddedMemberCount > 0 || pair.Value.HasAddedFields)
                {
                    paths.Add(pair.Key);
                }
            }

            return paths;
        }

        internal IReadOnlyList<string> ListActiveMethodKeys(string projectRelativePath)
        {
            Debug.Assert(!string.IsNullOrEmpty(projectRelativePath), "projectRelativePath must not be empty.");
            HotReloadFileGeneration generation = FindGeneration(projectRelativePath);
            if (generation == null)
            {
                return Array.Empty<string>();
            }

            List<MethodBase> methods = generation.ListActiveMethods();
            List<string> keys = new List<string>(methods.Count);
            for (int index = 0; index < methods.Count; index++)
            {
                keys.Add(HotReloadMethodKeys.FormatMethodLabel(methods[index]));
            }

            return keys;
        }

        internal IReadOnlyList<string> ListActiveAddedMethodKeys(string projectRelativePath)
        {
            Debug.Assert(!string.IsNullOrEmpty(projectRelativePath), "projectRelativePath must not be empty.");
            HotReloadFileGeneration generation = FindGeneration(projectRelativePath);
            return generation == null ? Array.Empty<string>() : generation.ListActiveAddedMethodKeys();
        }

        // Why path + key, not a domain-wide key lookup: identity is per file generation. The same
        // method key on another path is a different member.
        internal bool IsActiveMember(string projectRelativePath, string methodKey)
        {
            Debug.Assert(!string.IsNullOrEmpty(projectRelativePath), "projectRelativePath must not be empty.");
            Debug.Assert(!string.IsNullOrEmpty(methodKey), "methodKey must not be empty.");
            HotReloadFileGeneration generation = FindGeneration(projectRelativePath);
            return generation != null && generation.IsActiveMember(methodKey);
        }

        /// <summary>
        /// The added member the file's generation registered under the key, or null when the file
        /// has no generation or its generation registered none. Keyed by path for the reason
        /// IsActiveMember is.
        /// </summary>
        internal HotReloadAddedMemberInfo FindAddedMember(string projectRelativePath, string methodKey)
        {
            Debug.Assert(!string.IsNullOrEmpty(projectRelativePath), "projectRelativePath must not be empty.");
            Debug.Assert(!string.IsNullOrEmpty(methodKey), "methodKey must not be empty.");
            return FindGeneration(projectRelativePath)?.FindAddedMember(methodKey);
        }

        /// <summary>
        /// The live patches this domain holds on the methods one assembly declares on one type,
        /// which is what a run peels when an edited body matches that assembly's own code again.
        /// </summary>
        /// <remarks>
        /// Why an assembly and not a file path: the methods of a type an introduced-type artifact
        /// serves are patched from whichever file declares that type, so the file generation the
        /// patch sits in does not identify the type — only the assembly that declares it does.
        /// </remarks>
        internal IReadOnlyList<MethodBase> ListActiveMethodsDeclaredBy(
            Assembly assembly,
            HotReloadReflectionTypeName reflectionTypeName)
        {
            Debug.Assert(assembly != null, "assembly must not be null.");

            List<MethodBase> declared = new List<MethodBase>();
            foreach (KeyValuePair<string, HotReloadFileGeneration> pair in _generationsByPath)
            {
                List<MethodBase> active = pair.Value.ListActiveMethods();
                for (int index = 0; index < active.Count; index++)
                {
                    if (IsDeclaredBy(active[index], assembly, reflectionTypeName))
                    {
                        declared.Add(active[index]);
                    }
                }
            }

            return declared;
        }

        private static bool IsDeclaredBy(
            MethodBase method,
            Assembly assembly,
            HotReloadReflectionTypeName reflectionTypeName)
        {
            Type declaringType = method.DeclaringType;
            return declaringType != null
                && declaringType.Assembly == assembly
                && string.Equals(declaringType.FullName, reflectionTypeName.Value, StringComparison.Ordinal);
        }

        /// <summary>Whether a live hot-reload patch replaces the compiled body of the method.</summary>
        internal bool IsPatchActive(MethodBase method)
        {
            HotReloadFileGeneration generation = FindGenerationForMethod(method);
            return generation != null && generation.IsPatchActive(method);
        }

        /// <summary>Every method with a live hot-reload patch, in no particular order.</summary>
        internal IReadOnlyList<MethodBase> ListActiveMethods()
        {
            List<MethodBase> methods = new List<MethodBase>();
            foreach (KeyValuePair<string, HotReloadFileGeneration> pair in _generationsByPath)
            {
                methods.AddRange(pair.Value.ListActiveMethods());
            }

            return methods;
        }

        /// <summary>Active patches (method key + source file path), sorted by method key.</summary>
        internal IReadOnlyList<HotReloadActivePatchInfo> DescribeActivePatches()
        {
            List<HotReloadActivePatchInfo> patches = new List<HotReloadActivePatchInfo>();
            foreach (KeyValuePair<string, HotReloadFileGeneration> pair in _generationsByPath)
            {
                List<MethodBase> methods = pair.Value.ListActiveMethods();
                for (int index = 0; index < methods.Count; index++)
                {
                    patches.Add(
                        new HotReloadActivePatchInfo(
                            HotReloadMethodKeys.FormatMethodLabel(methods[index]),
                            pair.Value.Path,
                            methods[index].DeclaringType.Assembly.GetName().Name));
                }
            }

            patches.Sort((left, right) => string.CompareOrdinal(left.MethodKey, right.MethodKey));
            return patches;
        }

        /// <summary>
        /// Adds each call a live patch or a registered added member of any file makes into an added
        /// member, in no particular order.
        /// </summary>
        internal void CollectAddedMemberCalls(List<HotReloadAddedMemberCall> calls)
        {
            Debug.Assert(calls != null, "calls must not be null.");
            foreach (KeyValuePair<string, HotReloadFileGeneration> pair in _generationsByPath)
            {
                pair.Value.CollectAddedMemberCalls(calls);
            }
        }

        /// <summary>Active added members of one file, in no particular order.</summary>
        internal IReadOnlyList<HotReloadAddedMemberInfo> DescribeAddedMembersOfFile(string projectRelativePath)
        {
            Debug.Assert(!string.IsNullOrEmpty(projectRelativePath), "projectRelativePath must not be empty.");
            List<HotReloadAddedMemberInfo> members = new List<HotReloadAddedMemberInfo>();
            FindGeneration(projectRelativePath)?.DescribeAddedMembers(members);
            return members;
        }

        /// <summary>Active added members across every file, sorted by method key.</summary>
        internal IReadOnlyList<HotReloadAddedMemberInfo> DescribeAddedMembers()
        {
            List<HotReloadAddedMemberInfo> members = new List<HotReloadAddedMemberInfo>();
            foreach (KeyValuePair<string, HotReloadFileGeneration> pair in _generationsByPath)
            {
                pair.Value.DescribeAddedMembers(members);
            }

            members.Sort((left, right) => string.CompareOrdinal(left.MethodKey, right.MethodKey));
            return members;
        }

        /// <summary>
        /// The de-duplicated simple field names added to <paramref name="typeName"/> across every
        /// file. The name may be reflection form (<c>Outer+Inner</c>) or Cecil form
        /// (<c>Outer/Inner</c>); '/' is rewritten to '+' before lookup so callers do not normalize.
        /// </summary>
        internal IReadOnlyList<string> GetAddedFieldsForType(string typeName)
        {
            if (string.IsNullOrEmpty(typeName))
            {
                return Array.Empty<string>();
            }

            string normalizedType = typeName.Replace('/', '+');
            HashSet<string> unique = new HashSet<string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, HotReloadFileGeneration> pair in _generationsByPath)
            {
                pair.Value.CollectAddedFieldsForType(normalizedType, unique);
            }

            if (unique.Count == 0)
            {
                return Array.Empty<string>();
            }

            List<string> names = new List<string>(unique);
            names.Sort(StringComparer.Ordinal);
            return names;
        }

        /// <summary>
        /// The row describing one added field of <paramref name="typeName"/>, searched across every
        /// file's generation. The type may be spelled either way a nested type is spelled.
        /// </summary>
        internal bool TryGetAddedFieldDeclaration(
            string typeName,
            string fieldName,
            out HotReloadAddedFieldDeclaration declaration)
        {
            declaration = null;
            if (string.IsNullOrEmpty(typeName) || string.IsNullOrEmpty(fieldName))
            {
                return false;
            }

            foreach (KeyValuePair<string, HotReloadFileGeneration> pair in _generationsByPath)
            {
                if (pair.Value.TryGetAddedFieldDeclaration(typeName, fieldName, out declaration))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Every live added-field row: file path, then type, then field, all ordinal.</summary>
        internal IReadOnlyList<HotReloadAddedFieldDescription> DescribeAddedFields()
        {
            List<HotReloadAddedFieldDescription> descriptions = new List<HotReloadAddedFieldDescription>();
            foreach (KeyValuePair<string, HotReloadFileGeneration> pair in _generationsByPath)
            {
                pair.Value.DescribeAddedFields(descriptions);
            }

            descriptions.Sort(CompareAddedFieldDescriptions);
            return descriptions;
        }

        private static int CompareAddedFieldDescriptions(
            HotReloadAddedFieldDescription left,
            HotReloadAddedFieldDescription right)
        {
            int byPath = string.CompareOrdinal(left.ProjectRelativePath, right.ProjectRelativePath);
            if (byPath != 0)
            {
                return byPath;
            }

            int byType = string.CompareOrdinal(left.TypeName, right.TypeName);
            if (byType != 0)
            {
                return byType;
            }

            return string.CompareOrdinal(left.FieldName, right.FieldName);
        }

        /// <summary>
        /// The replacement display name recorded for a method key a signature change superseded.
        /// </summary>
        internal bool TryGetSupersededReplacement(string methodKey, out string replacementDisplayName)
        {
            foreach (KeyValuePair<string, HotReloadFileGeneration> pair in _generationsByPath)
            {
                if (pair.Value.TryGetSupersededReplacement(methodKey, out replacementDisplayName))
                {
                    return true;
                }
            }

            replacementDisplayName = null;
            return false;
        }

        /// <summary>
        /// The shim lookup pause-point resolves markers against, for a path spelled any way.
        /// </summary>
        internal HotReloadShimFileLookup LookupShimsForFile(string requestedPath)
        {
            return FindGenerationForRequestedPath(requestedPath)?.BuildShimLookup();
        }

        internal HotReloadAddedMethodAtLine FindAddedMethodContainingLine(string requestedPath, int line)
        {
            return FindGenerationForRequestedPath(requestedPath)?.FindAddedMethodContainingLine(line);
        }

        /// <summary>
        /// Whether the source the file's shim generation was compiled from now hashes differently,
        /// read through <paramref name="readContentHashOrNull"/> so the check needs no real file.
        /// False when there is no shim generation or the source cannot be read.
        /// </summary>
        internal bool HasShimSourceChangedOnDisk(string requestedPath, Func<string, string> readContentHashOrNull)
        {
            Debug.Assert(readContentHashOrNull != null, "readContentHashOrNull must not be null.");

            HotReloadFileGeneration generation = FindGenerationForRequestedPath(requestedPath);
            if (generation == null || !generation.HasShimGeneration)
            {
                return false;
            }

            string currentHash = readContentHashOrNull(generation.ShimSourcePath);
            return currentHash != null && generation.HasShimSourceChangedFrom(currentHash);
        }

        /// <summary>
        /// The display names of the active added fields declared with a serialization attribute
        /// that no earlier run has reported, sorted ordinal; the active set becomes the new record.
        /// Two fields that read the same in C# are both listed.
        /// </summary>
        /// <remarks>
        /// Why the owner path is part of the key rather than the assembly name: a generation knows
        /// its file and not its assembly, and a file belongs to exactly one assembly, so the path
        /// tells apart two assemblies that declare the same type and field names.
        /// </remarks>
        internal IReadOnlyList<string> TakeUnreportedSerializedAddedFields()
        {
            HashSet<string> activeKeys = new HashSet<string>(StringComparer.Ordinal);
            List<string> unreported = new List<string>();
            foreach (KeyValuePair<string, HotReloadFileGeneration> pair in _generationsByPath)
            {
                foreach (HotReloadSerializedAddedField field in pair.Value.SerializedAddedFields)
                {
                    string key = field.ToIdentityKey(pair.Key);
                    if (activeKeys.Add(key) && !_reportedSerializedAddedFields.Contains(key))
                    {
                        unreported.Add(field.ToDisplayName());
                    }
                }
            }

            unreported.Sort(StringComparer.Ordinal);
            _reportedSerializedAddedFields.Clear();
            _reportedSerializedAddedFields.UnionWith(activeKeys);
            return unreported;
        }

        /// <summary>
        /// Empties every store this domain owns and hands back the methods that were patched, so
        /// the caller can unpatch them and announce each transition. Harmony is not touched here.
        /// </summary>
        /// <remarks>
        /// Why the generations are dropped before Harmony is: Harmony rebuilds every patched method
        /// during UnpatchAll, and the pause-point transpiler guard must see those methods as
        /// unpatched so armed markers are re-instrumented into the restored original IL.
        /// Why every store: a revert-all has to leave the state a Domain Reload would. A new store
        /// whose contents only make sense within the current domain belongs in this method.
        /// Why HotReloadIntroducedTypeRegistry is not emptied: an introduced type's identity is
        /// fixed until the next Domain Reload, so a revert cannot drop it
        /// (docs/hot-reload-introduced-types.md).
        /// Why CompanionSources is not emptied: the files it names are what a reload applying the
        /// reverted changes again has to be given, and nothing reverted changed them.
        /// Why HotReloadPlayModeEntryDropLedger is not emptied: it lives on SessionState, and
        /// HotReloadCompositionRoot.Services.StatusExecutor.ExecuteRevertAll clears it through
        /// NotifyRevertAll, which then records the owner files of the introduced types this method
        /// leaves loaded.
        /// </remarks>
        internal IReadOnlyList<MethodBase> RevertAll()
        {
            IReadOnlyList<MethodBase> revertedMethods = ListActiveMethods();
            _generationsByPath.Clear();
            AppliedSources.Clear();
            DisplayedRemovedMembers.Clear();
            _reportedSerializedAddedFields.Clear();
            AddedFieldValues.Clear();
            Invocations.Clear();
            return revertedMethods;
        }

        /// <summary>Harmony patches plus added-method shims: what a run reports against PatchedTotal.</summary>
        internal int ActiveChangeCount
        {
            get
            {
                int count = 0;
                foreach (KeyValuePair<string, HotReloadFileGeneration> pair in _generationsByPath)
                {
                    count += pair.Value.ActivePatchCount + pair.Value.AddedMemberCount;
                }

                return count;
            }
        }

        internal int ActivePatchCount
        {
            get
            {
                int count = 0;
                foreach (KeyValuePair<string, HotReloadFileGeneration> pair in _generationsByPath)
                {
                    count += pair.Value.ActivePatchCount;
                }

                return count;
            }
        }

        /// <summary>
        /// Reads every active-change number once, so one report cannot mix two moments.
        /// </summary>
        /// <remarks>
        /// Why the introduced types belong in the total: they live in artifact assemblies the reload
        /// retained, so a Domain Reload unloads them exactly as it unloads a patch. A run that
        /// patched no method still has something to lose.
        /// </remarks>
        internal HotReloadActiveChangeSnapshot CountActiveChanges()
        {
            return new HotReloadActiveChangeSnapshot(ActiveChangeCount, IntroducedTypeCount);
        }

        // Why one accessor: the registry counts artifact assemblies as well as types, and a report
        // that reached for the artifact count would total two types of one batch as one.
        internal int IntroducedTypeCount => IntroducedTypes.ActiveTypeCount;
    }
}
