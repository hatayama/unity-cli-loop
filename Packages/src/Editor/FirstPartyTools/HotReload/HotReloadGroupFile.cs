using System.Collections.Generic;

using UnityEngine;

using UnityCompilationAssembly = UnityEditor.Compilation.Assembly;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// One edited file inside a group: what the run resolved for it, where its results go, and
    /// the per-file findings the group pipeline fills in as it proceeds.
    /// </summary>
    /// <remarks>
    /// Why per file (not per run): a group is transformed and compiled as a whole, but the unit
    /// that gets applied and reported is still the single file, so every stage needs the file its
    /// rows belong to. The assembly-level fields are repeated per file because assembly resolution
    /// runs before the run knows which files group together.
    /// </remarks>
    internal sealed class HotReloadGroupFile
    {
        internal HotReloadGroupFile(
            string assemblyResolvePath,
            string workerSourcePath,
            string projectRelativePath,
            string assemblyName,
            UnityCompilationAssembly compilationAssembly,
            HotReloadTypeHome home,
            string projectRoot,
            HotReloadFileSinks sinks,
            HotReloadNewSourceMembershipEvidence newSourceMembershipEvidence = null)
        {
            Debug.Assert(!string.IsNullOrEmpty(assemblyResolvePath), "assemblyResolvePath must not be empty.");
            Debug.Assert(!string.IsNullOrEmpty(workerSourcePath), "workerSourcePath must not be empty.");
            Debug.Assert(!string.IsNullOrEmpty(projectRelativePath), "projectRelativePath must not be empty.");
            Debug.Assert(!string.IsNullOrEmpty(assemblyName), "assemblyName must not be empty.");
            Debug.Assert(compilationAssembly != null, "compilationAssembly must not be null.");
            Debug.Assert(home != null, "home must not be null.");
            Debug.Assert(!string.IsNullOrEmpty(projectRoot), "projectRoot must not be empty.");
            Debug.Assert(sinks != null, "sinks must not be null.");

            AssemblyResolvePath = assemblyResolvePath;
            WorkerSourcePath = workerSourcePath;
            ProjectRelativePath = projectRelativePath;
            AssemblyName = assemblyName;
            CompilationAssembly = compilationAssembly;
            Home = home;
            ProjectRoot = projectRoot;
            Sinks = sinks;
            NewSourceMembershipEvidence = newSourceMembershipEvidence;
        }

        // Why the evidence travels with a sibling: a file the compiled source list does not name
        // is re-checked against it before the run reverts, and a sibling pulled in without it
        // would be refused as a new source no one vouched for.
        internal static HotReloadGroupFile ForActiveSibling(
            HotReloadGroupFile template,
            string projectRelativePath,
            string workerSourcePath,
            HotReloadFileSinks sinks,
            HotReloadNewSourceMembershipEvidence newSourceMembershipEvidence,
            HotReloadSiblingBaselineNotices siblingBaselineNotices)
        {
            Debug.Assert(template != null, "template must not be null.");
            Debug.Assert(siblingBaselineNotices != null, "siblingBaselineNotices must not be null.");
            HotReloadGroupFile sibling = new HotReloadGroupFile(
                projectRelativePath,
                workerSourcePath,
                projectRelativePath,
                template.AssemblyName,
                template.CompilationAssembly,
                template.Home,
                template.ProjectRoot,
                sinks,
                newSourceMembershipEvidence);
            sibling.SiblingBaselineNotices = siblingBaselineNotices;
            return sibling;
        }

        // Where a re-applied sibling's missing-baseline notice goes instead of its own warnings;
        // null for a file the caller passed, which keeps one warning per file.
        internal HotReloadSiblingBaselineNotices SiblingBaselineNotices { get; private set; }

        // Only ForActiveSibling sets the notices, so they mark a file the run pulled in itself.
        internal bool ReappliedSibling => SiblingBaselineNotices != null;

        // Set for an input the run chose from compile snapshots because the caller omitted the
        // files; never for a re-applied sibling. Only such a file may be left out of its group,
        // because the caller did not choose to pass it.
        internal bool IsDefaultSelected { get; set; }

        // The path the caller asked to reload, used as the outcome file path.
        internal string AssemblyResolvePath { get; }

        // The path the worker reads the edited text from; a test override copy may differ.
        internal string WorkerSourcePath { get; }

        internal string ProjectRelativePath { get; }

        internal string AssemblyName { get; }

        internal UnityCompilationAssembly CompilationAssembly { get; }

        // Where this file's patch target types live.
        internal HotReloadTypeHome Home { get; }

        internal string TargetDllPath => Home.DllPath;

        internal string ProjectRoot { get; }

        internal HotReloadFileSinks Sinks { get; }

        // Null for a source already present in CompilationPipeline.sourceFiles.
        internal HotReloadNewSourceMembershipEvidence NewSourceMembershipEvidence { get; }

        // Verified snapshot text of this file, or null when it has no baseline.
        internal string SnapshotSource { get; set; }

        // Why SnapshotSource is null, so the missing-baseline warning can tell a file a compile
        // would fix from one no compile gives a baseline to. None while SnapshotSource is set.
        internal HotReloadSnapshotMissReason SnapshotMissReason { get; set; }

        // Set by the preparation stage when this file declares a type hot reload introduces or
        // already introduced. Why it is carried instead of read off the transform output: only
        // the preparation run plans introduced types, so the transform run's rows are empty for
        // every file and would answer no to a question the preparation already answered.
        internal bool DeclaresIntroducedType { get; set; }

        // What the type notices say about the types this file declares and hot reload refused to
        // introduce, in the words of the warnings: each is an edit of the file that waits for a
        // compile.
        internal List<string> RefusedTypeNotices { get; } = new List<string>();

        // Why apart from DeclaresIntroducedType: that one's warning calls the missing baseline
        // expected, while here the notice already says the file needs a compile.
        internal bool DeclaresRefusedIntroducedType => RefusedTypeNotices.Count > 0;

        // Patch labels already active for this file when the group's apply started. Snapshotted
        // because a run mutates the ledgers between files.
        internal HashSet<string> SnapshotLabels { get; set; }

        internal HashSet<string> SnapshotAddedLabels { get; set; }

        // The snapshotted added labels a proxy was forwarding as Unity messages. Empty outside
        // Play Mode, where no proxy is attached and deactivating a message changes nothing live.
        internal HashSet<string> SnapshotForwardedUnityMessageLabels { get; set; }

        // Set when a group-level stage already failed this file, so the apply loop must leave
        // its generations alone and keep the patches of the previous run in place.
        internal bool SkipApply { get; set; }

        // Set on every file of a group hot reload refused as a whole, whichever of them is the cause:
        // the others get no row, and would otherwise look like files that had nothing to apply.
        internal bool IsGroupRefused { get; set; }

        // This file's row set inside the group worker output.
        internal TransformWorkerFileOutputDto FileOutput { get; set; }

        internal int UnchangedMethodCount { get; set; }

        internal int RevertedUnchangedCount { get; set; }

        // Added field and const display names to commit for this file, as resolved by the stage
        // that produced the entries actually applied (first pass, gate retry or isolation retry).
        internal string[] AddedFieldNames { get; set; }

        // The initializer text of each AddedFieldNames entry, in the same order.
        internal string[] AddedFieldInitializers { get; set; }

        // What each added field of this file declares: its store key, declaring type, declared
        // type and staticness. Resolved by the same stage that produced AddedFieldNames.
        internal TransformWorkerAddedFieldDeclarationDto[] AddedFieldDeclarations { get; set; }

        internal string[] AddedConstNames { get; set; }

        // Added field names this file actually committed while its generation was cleared,
        // so the run reports what the ledger now holds. Why only that path: a file the group
        // never applied (a group-level failure, a preflight failure) committed nothing, and
        // reporting names it did not write would make the response disagree with the ledger.
        internal string[] ClearedAddedFieldNames { get; set; }
    }
}
