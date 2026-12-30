using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Input payload written for the out-of-process transform worker (UTF-8 JSON, no BOM).
    /// </summary>
    [Serializable]
    internal sealed class TransformWorkerInputDto
    {
        // Null/empty retains the existing transform operation for callers that predate planning.
        public string operation;

        // Edited files this worker run must transform together. One or more; every source must
        // belong to the same compilation assembly so a single shim assembly can host them all.
        public TransformWorkerSourceDto[] sources;

        public string[] defines;
        public string[] referencePaths;
        public string targetTypesAssemblyPath;
        public string targetAssemblyName;
        public string targetAssemblyMvid;

        // Method keys (see HotReloadMethodKeys.BuildMethodKey) already reported Failed from a
        // first compile round; the retry worker run drops these methods entirely.
        public string[] excludedMethodKeys;

        // Added-method keys whose shim bodies failed the first compile. Distinct from
        // excludedMethodKeys so a healthy added shim is not dropped when an existing method fails
        // (G1), while a broken added body can still be excluded together with its callers.
        public string[] excludedAddedMethodKeys;

        // Absolute paths of every source file in the edited file's compilation assembly.
        // The worker scans these for global using directives. Null/omitted is treated as empty.
        public string[] assemblySourcePaths;

        // Absolute paths of snapshot-mismatched sibling sources in the same compilation assembly.
        // The worker scans these for const drift the edited file's syntax tree cannot see.
        // Null/omitted is treated as empty.
        public string[] changedSiblingSourcePaths;

        // True only when changedSiblingSourcePaths is the complete list: the snapshot directory was
        // scanned and the list was not truncated. False/omitted makes the worker treat the other
        // parts of every partial type as unverified.
        public bool changedSiblingScanComplete;

        // Retained introduced-type assemblies the worker may bind against. Each record carries the
        // complete identity and the reference path together, so the worker can confirm the file it
        // resolved really is the assembly the record claims before it normalizes anything through
        // it. Null/omitted is treated as empty.
        public TransformWorkerIntroducedTypeArtifactDto[] introducedTypeArtifacts;

        // Labels (see HotReloadMethodKeys.FormatMethodLabel) of the edited files' methods that an
        // earlier reload patched or added and that are still active when this run starts. A
        // skipped writer among them may still assign an added field through that earlier body, so
        // the skipped-writer warning does not claim the default value. Null/omitted is treated as
        // empty (no earlier patch or added method).
        public string[] activeMethodLabels;
    }

    /// <summary>
    /// One retained introduced-type assembly a worker run may bind against.
    /// </summary>
    [Serializable]
    internal sealed class TransformWorkerIntroducedTypeArtifactDto
    {
        // Complete assembly identity display name of the artifact assembly, not a simple name.
        // The worker rejects the record when the assembly it resolves from referencePath reports
        // a different identity, so a self-reported name alone can never drive normalization.
        public string assemblyFullName;

        // Absolute path the artifact assembly is referenced from.
        public string referencePath;

        // Types this artifact holds, with the original identity each one must normalize back to.
        public TransformWorkerIntroducedTypeArtifactTypeDto[] types;

        // True for the artifact this run prepared from its new files. Its types are introduced by
        // this reload, so a refusal must not describe them as retained by an earlier one.
        public bool preparedByThisRun;
    }

    /// <summary>
    /// One retained type inside an introduced-type artifact assembly.
    /// </summary>
    [Serializable]
    internal sealed class TransformWorkerIntroducedTypeArtifactTypeDto
    {
        // Metadata name of the type as it exists inside the artifact assembly.
        public string metadataName;

        // Assembly the type is attributed to once normalized: the assembly its source belongs to.
        public string originalAssemblyName;

        public string originalAssemblyMvid;

        // Project-relative forward-slash path of the source the retained type was planned from.
        public string ownerProjectRelativePath;

        // Fingerprint the retained type was planned with. A declaration may only be removed from
        // the tree the transform binds against when the source still produces this value.
        public string declarationFingerprint;

        // Hash of the owner file as the last reload applied it, set only when that reload applied
        // the whole file. Null otherwise. A source with the same hash holds no change of its own,
        // only what earlier reloads already applied.
        public string ownerAppliedSourceHash;
    }

    /// <summary>
    /// One edited file inside a transform worker run.
    /// </summary>
    [Serializable]
    internal sealed class TransformWorkerSourceDto
    {
        // Absolute path the worker reads the edited text from. May be a temp override copy.
        public string sourcePath;

        // Project-relative forward-slash path baked into #line document names so shim compile
        // diagnostics map back to the user's file (not the temp HotReloadShim.cs path).
        public string projectRelativePath;

        // Verified snapshot text for edited-method detection. Null = no baseline, patch all methods.
        // Why pass text (not a path): avoids an IO race between orchestrator verification and worker
        // read that would crash the whole file under the no-try-catch policy.
        public string snapshotSource;

        // True for a file the run pulled in to re-bind its active patches, not one the caller
        // passed. An older worker ignores it, which only keeps today's Failed rows for such files.
        public bool reappliedSibling;
    }

    /// <summary>
    /// Per-file half of the transform worker output; one entry per input source, same order.
    /// </summary>
    [Serializable]
    internal sealed class TransformWorkerFileOutputDto
    {
        // Echoes TransformWorkerSourceDto.projectRelativePath of the source this row set describes.
        public string projectRelativePath;

        // SHA-256 (lowercase hex) of the raw source bytes the worker actually read.
        // Empty when the worker returned before reading the file.
        public string sourceContentSha256;

        public string[] parseErrors;
        public string[] declarationDriftWarnings;

        // Names the edits of this file that wait for a compile, such as a field initializer or the
        // value of a const. Kept apart from declarationDriftWarnings, which hold a warning about
        // each of them as well, so that nobody has to match texts to know whether the whole file is
        // live.
        public string[] unappliedEditWarnings;

        // True when snapshotSource was provided but a duplicate syntax-method key on either side
        // disabled baseline comparison (silent patch-all fallback). False when snapshotSource is null.
        public bool baselineDisabledByDuplicateKeys;

        // Members present in the snapshot (or compiled assembly for fields) but absent from the
        // edited source. Null/omitted deserializes as empty after client coalesce.
        public TransformWorkerRemovedMemberDto[] removedMembers;

        // Compiled identities of methods that left the edited file (or whose return type changed).
        // Null/omitted deserializes as empty after client coalesce.
        public TransformWorkerRemovedMethodSignatureDto[] removedMethodSignatures;

        // Source-level names ("Ns.Type.field") of fields this reload added via store rewrite.
        // Null/omitted deserializes as empty after client coalesce.
        public string[] addedFieldNames;

        // One entry per addedFieldNames entry, in the same order: the normalized initializer text
        // of that field, empty when it is declared without one. A shorter row means the worker
        // did not report them, and the run compares nothing.
        public string[] addedFieldInitializers;

        // One entry per addedFieldNames entry, in the same order: everything an added field has to
        // be named and type-checked by outside a shim. A shorter row means the worker did not
        // report them, and no added field of this file can be validated.
        public TransformWorkerAddedFieldDeclarationDto[] addedFieldDeclarations;

        // Source-level names of added consts folded into edited bodies as literals.
        // Null/omitted deserializes as empty after client coalesce.
        public string[] addedConstNames;

        // Transform run: members this source adds to a compiled enum, as "<enum>.<member>".
        // Null/omitted deserializes as empty after client coalesce.
        public string[] addedEnumMemberNames;

        public TransformWorkerIntroducedTypeDto[] introducedTypes;

        public TransformWorkerReasonDto[] introducedTypeDiagnostics;

        // The declarations this run did not introduce because the domain already retains an
        // assembly for them. Reported so a reload can name the types it bound from an active
        // artifact; introducing them again is what the transform refuses.
        public TransformWorkerIntroducedTypeReuseDto[] introducedTypeReuses;

        // Prepare run only: names of members the file declares on a compiled or retained type
        // that the type does not hold yet, so a failed introduced-type compilation can tell a
        // member this reload adds from a typo. Null/omitted deserializes as empty.
        public string[] plannedAddedMemberNames;

        // Prepare run only: members the file adds to a compiled enum, which hot reload cannot
        // add, each as "<enum C# display name>.<member>" so a failed introduced-type compilation
        // can match both the type and the member of a CS0117 before pointing at the enum-member
        // warning. Null/omitted deserializes as empty.
        public string[] plannedAddedEnumMemberNames;

        // Prepare run only: the file's const and enum-member drift warnings, surfaced when the
        // run stops before the transform run reports them. Null/omitted deserializes as empty.
        public string[] preparedDeclarationDriftWarnings;
    }

    /// <summary>
    /// One added field, described well enough to validate a value written into the store from
    /// outside a shim.
    /// </summary>
    [Serializable]
    internal sealed class TransformWorkerAddedFieldDeclarationDto
    {
        // The key the shims pass to the added-field store; nested types use '/'.
        public string fieldKey;

        // The declaring type as the key spells it; nested types use '/'.
        public string declaringTypeMetadataName;

        public string fieldName;

        // Assembly-qualified name of the field's declared type. Empty when the worker could not
        // name the type, which is what stops a caller from wiring it.
        public string declaredTypeAssemblyQualifiedName;

        public bool isStatic;

        // Whether the declaration carries SerializeField, SerializeReference or
        // FormerlySerializedAs, which Unity cannot honor for a field it never compiled.
        public bool hasSerializationAttribute;
    }

    /// <summary>
    /// One declaration a preparation run bound from an already active artifact instead of
    /// introducing it a second time.
    /// </summary>
    [Serializable]
    internal sealed class TransformWorkerIntroducedTypeReuseDto
    {
        public string metadataName;

        public string originalAssemblyName;

        public string originalAssemblyMvid;

        public bool bodyEdited;
    }

    /// <summary>
    /// One top-level type declaration prepared by the transform worker for an artifact assembly.
    /// </summary>
    [Serializable]
    internal sealed class TransformWorkerIntroducedTypeDto
    {
        public string originalAssemblyName;
        public string originalAssemblyMvid;
        public string metadataName;
        public string ownerProjectRelativePath;
        public string declarationFingerprint;
        public string source;

        // Entry keys of the methods whose bodies source stubs; the artifact may only be activated
        // once this run patches every one of them. Null/omitted deserializes as empty after
        // client coalesce.
        public string[] stubbedMethodKeys;
    }

    /// <summary>
    /// Output payload read from the out-of-process transform worker.
    /// </summary>
    [Serializable]
    internal sealed class TransformWorkerOutputDto
    {
        public string shimSource;
        public TransformWorkerEntryDto[] entries;
        public TransformWorkerSkippedDto[] skipped;

        // Per-file results, in the same order and count as TransformWorkerInputDto.sources.
        // Null/omitted deserializes as empty after client coalesce.
        public TransformWorkerFileOutputDto[] files;

        // Run-level failures that cannot be attributed to any single source (for example a
        // missing or empty sources array). Per-file failures belong in files[i].parseErrors.
        public string[] parseErrors;

        // Const-drift warnings collected from snapshot-mismatched sibling sources.
        // Kept separate from declarationDriftWarnings so the orchestrator can dedupe
        // sibling-derived text without collapsing own-file duplicate-input warnings.
        public string[] siblingConstDriftWarnings;

        // Identities of methods left untouched because they match the verified snapshot.
        // Null/empty means none (or no baseline). UnchangedTotal is derived from Length.
        public TransformWorkerUnchangedMethodDto[] unchangedMethods;

        // True when any emitted shim type contains Harmony accessor delegates. Drives Harmony
        // reference injection; patchKind "addedMethod" entries can also need accessors (B2).
        public bool hasAccessorDelegates;

        // True when any emitted shim body rewrites an added-field access to HotReloadAddedFieldStore.
        // Drives ToolContracts assembly injection at both the first compile and isolation retry.
        public bool hasAddedFieldRewrites;

        // Milliseconds of each stage inside the worker, in the order the worker ran them. Only the
        // request timing vibe entry reads them. Output of an older worker has none, so null.
        public TransformWorkerTimingStepDto[] timings;
    }

    /// <summary>
    /// One stage inside the worker and the milliseconds it took.
    /// </summary>
    [Serializable]
    internal sealed class TransformWorkerTimingStepDto
    {
        public string step;

        // Why int and not long: the worker writes an int, and the DTO sync test maps int only.
        public int ms;
    }

    [Serializable]
    internal sealed class TransformWorkerRemovedMethodSignatureDto
    {
        public string typeMetadataName;
        public string methodName;
        public string[] parameterTypeFullNames;

        // Open generic arity. 0 for non-generic methods so existing keys stay unchanged.
        public int genericArity;

        // Who may go on calling the method although no source names it any more: compiled code through
        // the base class of an override, and Unity when the method is one of its messages.
        public bool isOverride;
        public bool isMonoBehaviourInstanceMethod;
    }

    [Serializable]
    internal sealed class TransformWorkerRemovedMemberDto
    {
        // "method" | "field"
        public string kind;
        public string name;
    }

    [Serializable]
    internal sealed class TransformWorkerUnchangedMethodDto
    {
        // Project-relative forward-slash path of the file this row was produced from.
        // Why: once several edited files share one shim assembly, a row must say which file it
        // came from; it is the projectRelativePath of the TransformWorkerSourceDto that produced it.
        public string sourceProjectRelativePath;

        public string typeMetadataName;
        public string methodName;
        public string[] parameterTypeFullNames;

        // Open generic arity. 0 for non-generic methods so existing keys stay unchanged.
        public int genericArity;

        // Simple name of the assembly this method's type is served from, when that is not the
        // assembly the edited file belongs to. Null/empty means the edited file's own assembly,
        // which is every row until a retained artifact serves the type.
        public string homeAssemblyName;
    }

    [Serializable]
    internal sealed class TransformWorkerEntryDto
    {
        // Project-relative forward-slash path of the file this row was produced from.
        // Why: once several edited files share one shim assembly, a row must say which file it
        // came from; it is the projectRelativePath of the TransformWorkerSourceDto that produced it.
        public string sourceProjectRelativePath;

        public string typeMetadataName;
        public string methodName;
        public string[] parameterTypeFullNames;

        // Open generic arity. 0 for non-generic methods so existing keys stay unchanged.
        public int genericArity;

        public string shimTypeName;
        public string shimMethodName;

        // "transplant" | "delegation" | "addedMethod". Null/empty is treated as transplant by the orchestrator.
        public string patchKind;

        // Method keys of added methods this entry's body calls. Null/omitted is empty.
        // Isolation retry excludes these callers instead of dropping the added-method shim (G1).
        public string[] calledAddedMethodKeys;

        // 1-based, both ends inclusive, within the original edited source file (not shimSource).
        // Used to attribute shim compile errors whose #line-mapped locations fall in this method.
        public int sourceStartLine;
        public int sourceEndLine;

        // Null/empty unless the method is a one-shot lifecycle method or an added method with a
        // test attribute.
        public string lifecycleNote;

        // True when this addedMethod entry replaces a compiled method whose return type changed.
        public bool replacesCompiledMethod;

        // Simple name of the assembly the patched method lives in, when that is not the assembly
        // the edited file belongs to. Null/empty means the edited file's own assembly, which is
        // every row until a retained artifact serves the type.
        public string homeAssemblyName;
    }

    /// <summary>
    /// A reason the worker reports, carried as a code plus the values its sentence needs.
    /// The sentence itself is built on the Editor side by HotReloadWorkerReasonText.
    /// </summary>
    [Serializable]
    internal sealed class TransformWorkerReasonDto
    {
        public HotReloadWorkerReasonCode code;

        // Values substituted into the code's sentence, in the order they appear in it.
        // Null when the sentence takes none.
        public string[] args;

        // The fragment a composed reason ends with, such as the reason an accessor rewrite was
        // unavailable. Null when the code does not compose.
        public TransformWorkerReasonDto detail;

        // Metadata names of the compiled types the sentence names, for the Editor to resolve to the
        // files that declare them before the sentence is worded. Null when the reason names none.
        public string[] typeMetadataNames;

        // Project-relative forward-slash paths of the files declaring the typeMetadataNames types.
        // The worker fills it for a type only its compilation can place, such as the source copy
        // an introduced type's signature now differs from; otherwise the Editor fills it from the
        // compiled assembly's debug data. A type neither can place is left out. Null until one of
        // them resolves the types, and for a reason that names none.
        public string[] declaringFiles;

        // Project-relative forward-slash paths of the run's files that build the split types from
        // source, for a reason whose compiled signature still names the compiled copies. Apart from
        // declaringFiles, which name the files of the compiled API instead. Null for other reasons.
        public string[] splitSourceFiles;
    }

    [Serializable]
    internal sealed class TransformWorkerSkippedDto
    {
        // Project-relative forward-slash path of the file this row was produced from.
        // Why: once several edited files share one shim assembly, a row must say which file it
        // came from; it is the projectRelativePath of the TransformWorkerSourceDto that produced it.
        public string sourceProjectRelativePath;

        public string method;
        public TransformWorkerReasonDto reason;
        // Wire key of the skipped method. Why: the isolation-retry closure must add this in
        // the same format as calledAddedMethodKey and ExcludedAddedMethodKeys; `method` is the
        // display label and would not match the next hop.
        public string methodKey;
        // Callee wire key. Set only when reason is UnavailableAddedCall.
        public string calledAddedMethodKey;
    }
}
