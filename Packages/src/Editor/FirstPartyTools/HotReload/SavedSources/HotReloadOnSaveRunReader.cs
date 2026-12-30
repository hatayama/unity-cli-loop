using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads from the result of a run what became of each of its files, in the terms of reload on
    /// save: a run reports methods and types, while a save is about a file.
    /// </summary>
    internal static class HotReloadOnSaveRunReader
    {
        private const int MaxNamesPerSentence = 5;
        private const string PartlyLiveSentence = "The other edits of the file are live.";
        private const string ReasonOfUnexplainedRefusal = "Hot reload refused it without saying why.";

        // Format: why hot reload skipped the method.
        private const string KeepsEarlierBodyFormat =
            "What runs is still the body an earlier reload applied. {0}";

        // Format: the words of the compiler.
        private const string NoLongerCompilesFormat =
            "The method does not compile with what was saved since ({0}).";

        // Format: the refused files.
        private const string HeldBackFormat =
            "Hot reload refused {0}, and it applies the edits of an assembly together or not at all.";

        /// <param name="result">The run, whoever asked for it.</param>
        /// <param name="isAnyLeftOut">Whether the run was told not to take a refused file along.</param>
        /// <param name="callerWarnings">What the run leaves for the caller to do, beyond its own warnings.</param>
        /// <param name="oneTimeWarnings">What has happened with this run and no later one says.</param>
        /// <param name="toProjectRelativeScriptPath">Turns the path of a row into the path of its file.</param>
        internal static HotReloadOnSaveRun Read(
            HotReloadOrchestratorResult result,
            bool isAnyLeftOut,
            IReadOnlyList<string> callerWarnings,
            IReadOnlyList<string> oneTimeWarnings,
            Func<string, string> toProjectRelativeScriptPath)
        {
            StringComparer pathComparer = HotReloadSourcePathNormalizer.ProjectRelativePathComparer();
            ILookup<string, Refusal> refusalsByPath = ListRefusals(result, toProjectRelativeScriptPath)
                .ToLookup(refusal => refusal.Path, pathComparer);
            HashSet<string> partlyLivePaths = new HashSet<string>(
                ListLivePaths(result).Select(toProjectRelativeScriptPath),
                pathComparer);
            ILookup<string, string> causesByRefusedAssembly = ListCauses(result.Files, refusalsByPath);
            List<HotReloadOnSaveOutcome> outcomes = new List<HotReloadOnSaveOutcome>();
            foreach (IGrouping<string, HotReloadRunFile> file in result.Files.GroupBy(file => file.ProjectRelativePath, pathComparer))
            {
                string hash = file.Last().ContentSha256;
                string refusedAssembly = file.Last().RefusedAssemblyName;
                Refusal[] refusals = OrderCauses(refusalsByPath[file.Key]);
                string[] causes = refusedAssembly == null
                    ? Array.Empty<string>()
                    : causesByRefusedAssembly[refusedAssembly].Distinct(pathComparer).ToArray();
                // Why before its own refusals: a skipped method or an edit that waits for a compile stops
                // no other edit, and without the refused file the rest of this one may go live.
                if (refusedAssembly != null && !causes.Contains(file.Key, pathComparer))
                {
                    outcomes.Add(HotReloadOnSaveOutcome.HeldBack(file.Key, hash, DescribeHoldUp(causes, refusals)));
                    continue;
                }

                if (refusals.Length > 0)
                {
                    string reason = DescribeRefusals(refusals, partlyLivePaths.Contains(file.Key));
                    bool isRefused = refusedAssembly != null || refusals[0].Rank == RefusalRank.WholeFile;
                    outcomes.Add(isRefused
                        ? HotReloadOnSaveOutcome.NotLive(file.Key, hash, reason)
                        : HotReloadOnSaveOutcome.NotLiveInPart(file.Key, hash, reason));
                    continue;
                }

                bool isChanged = file.Any(read => read.IsChanged);
                outcomes.Add(isChanged
                    ? HotReloadOnSaveOutcome.Applied(file.Key, hash)
                    : HotReloadOnSaveOutcome.NothingToApply(file.Key, hash));
            }

            bool isAnyRefused = isAnyLeftOut
                || outcomes.Any(outcome => outcome.Kind == HotReloadOnSaveOutcomeKind.NotLive);
            // Why not of a refused assembly: every file of it goes on as it was.
            HashSet<string> refusedPaths = new HashSet<string>(
                result.Files.Where(file => file.RefusedAssemblyName != null).Select(file => file.ProjectRelativePath),
                pathComparer);
            IEnumerable<HotReloadMethodOutcome> stayedBehind = SelectStayedBehind(result, isAnyRefused, toProjectRelativeScriptPath)
                .Where(method => !refusedPaths.Contains(toProjectRelativeScriptPath(method.FilePath)));
            return new HotReloadOnSaveRun(
                outcomes,
                SelectWarnings(result)
                    .Concat(NameMethodsPerText(stayedBehind, DescribeEarlierBody))
                    .Concat(callerWarnings)
                    .Concat(DescribeNotes(result.Methods))
                    .ToArray(),
                HotReloadEditorReadyRetry.Decide(CollectFailureKinds(result)),
                oneTimeWarnings);
        }

        // The files for which hot reload refused each assembly.
        private static ILookup<string, string> ListCauses(
            IReadOnlyList<HotReloadRunFile> files,
            ILookup<string, Refusal> refusalsByPath)
        {
            return files
                .Where(file => file.RefusedAssemblyName != null)
                .GroupBy(file => file.RefusedAssemblyName, StringComparer.Ordinal)
                .SelectMany(assembly => SelectCauses(assembly.ToArray(), refusalsByPath))
                .ToLookup(file => file.RefusedAssemblyName, file => file.ProjectRelativePath, StringComparer.Ordinal);
        }

        // Why skipped methods only when no file says more: hot reload applies the others without them, but
        // an assembly with nothing else to apply is refused for them alone.
        private static HotReloadRunFile[] SelectCauses(
            IReadOnlyList<HotReloadRunFile> assembly,
            ILookup<string, Refusal> refusalsByPath)
        {
            HotReloadRunFile[] refused = SelectRefusedUpTo(RefusalRank.Failed, assembly, refusalsByPath);
            return refused.Length > 0
                ? refused
                : SelectRefusedUpTo(RefusalRank.Skipped, assembly, refusalsByPath);
        }

        private static HotReloadRunFile[] SelectRefusedUpTo(
            RefusalRank weakest,
            IReadOnlyList<HotReloadRunFile> files,
            ILookup<string, Refusal> refusalsByPath)
        {
            return files
                .Where(file => refusalsByPath[file.ProjectRelativePath].Any(refusal => refusal.Rank <= weakest))
                .ToArray();
        }

        // Why not the words on files that were taken along, left as they were or read again: one of them
        // would follow almost every save, and what they ask for, to pass a file to hot reload, happens
        // by itself.
        // Why not an edit that waits for a compile either: it is the reason its file is not live. The
        // added messages Unity does not call yet are such edits, which the run names in one line for all
        // files.
        // Why not the line on skipped methods that go on running an earlier body: it sends the reader to
        // the rows of the run, which the answer about a save does not have. They are described here.
        // Why not a missing baseline that is to be expected: it would follow every save of a script with
        // a new type, and there is nothing to do about it.
        // Why not the line on a new constant: it asks for a compile once a script outside the run has to see
        // the constant, while one of the same assembly that is saved later does see it, as the reload on save
        // reads both again. One of another assembly does not, and is refused with a reason when it is saved.
        private static IEnumerable<string> SelectWarnings(HotReloadOrchestratorResult result)
        {
            IEnumerable<string> onFilesReadAgain = result.Files.Select(file => string.Format(
                CultureInfo.InvariantCulture,
                HotReloadConstants.UnchangedSourceNonBaselineWarningFormat,
                file.ProjectRelativePath));
            HashSet<string> leftOut = new HashSet<string>(
                result.Files.SelectMany(file => file.UnappliedEdits)
                    .Concat(result.SiblingWarnings)
                    .Concat(onFilesReadAgain),
                StringComparer.Ordinal);
            return result.Warnings.Where(warning => !leftOut.Contains(warning)
                && !HotReloadUnityMessageNotes.IsNotForwardedWarning(warning)
                && !HotReloadWorkerNoticeAppender.IsExpectedMissingBaseline(warning)
                && !HotReloadWorkerNoticeAppender.IsOnNewConst(warning)
                && !HotReloadAppliedSourceLifecycle.IsSkippedKeepsEarlierPatchWarning(warning));
        }

        // The methods that go on running an earlier body although the file they are in is not refused,
        // which nothing else tells: nobody saved that file.
        private static IEnumerable<HotReloadMethodOutcome> SelectStayedBehind(
            HotReloadOrchestratorResult result,
            bool isAnyRefused,
            Func<string, string> toProjectRelativeScriptPath)
        {
            HotReloadReappliedSiblingFiles activePatchSiblings =
                HotReloadReappliedSiblingFiles.ForActivePatches(result, toProjectRelativeScriptPath);
            return result.Methods.Where(method => method.KeepsEarlierBody
                && !HotReloadCompileFallbackDecider.IsUnappliedMethod(method, activePatchSiblings)
                && !(isAnyRefused && NeedsWhatAnotherFileHolds(method)));
        }

        // Why asked: with a refused file in the run or left out of it, such a method goes on calling what
        // that file held before, and the file is said to be refused.
        private static bool NeedsWhatAnotherFileHolds(HotReloadMethodOutcome method)
        {
            switch (method.WorkerReason?.Code)
            {
                case HotReloadWorkerReasonCode.MethodTransformSiblingBodyBindsCompiledType:
                case HotReloadWorkerReasonCode.EditorIsolatedAddedMethodCaller:
                case HotReloadWorkerReasonCode.AddedMethodUnavailableAddedCall:
                case HotReloadWorkerReasonCode.AddedPropertyUnavailableAddedProperty:
                    return true;
                default:
                    return false;
            }
        }

        // Why words of its own where a name is gone: the reason of the run asks for the file with that
        // name to be passed, while it was saved without it.
        private static string DescribeEarlierBody(HotReloadMethodOutcome method)
        {
            string reason = method.WorkerReason?.Code == HotReloadWorkerReasonCode.MethodTransformSiblingBodyUnbound
                ? string.Format(CultureInfo.InvariantCulture, NoLongerCompilesFormat, method.WorkerReason.Args[0])
                : method.Reason;
            return string.Format(CultureInfo.InvariantCulture, KeepsEarlierBodyFormat, reason);
        }

        private static IEnumerable<Refusal> ListRefusals(
            HotReloadOrchestratorResult result,
            Func<string, string> toProjectRelativeScriptPath)
        {
            HotReloadReappliedSiblingFiles activePatchSiblings =
                HotReloadReappliedSiblingFiles.ForActivePatches(result, toProjectRelativeScriptPath);
            foreach (HotReloadMethodOutcome method in result.Methods)
            {
                if (HotReloadCompileFallbackDecider.IsUnappliedMethod(method, activePatchSiblings)
                    && !string.IsNullOrEmpty(method.FilePath))
                {
                    yield return new Refusal(
                        toProjectRelativeScriptPath(method.FilePath),
                        method.Method,
                        method.Reason,
                        RankOf(method));
                }
            }

            foreach (HotReloadIntroducedTypeOutcome type in result.IntroducedTypes)
            {
                if (HotReloadCompileFallbackDecider.IsUnappliedType(type, activePatchSiblings)
                    && type.OwnerProjectRelativePath.Length > 0)
                {
                    yield return new Refusal(
                        type.OwnerProjectRelativePath,
                        type.MetadataName,
                        type.Reason,
                        RefusalRank.Failed);
                }
            }

            // Why the last one and all its edits in one: a file that is in the run twice was read last
            // for the second one, and one compile brings in everything that waits for it.
            IEnumerable<HotReloadRunFile> lastReads = result.Files
                .GroupBy(file => file.ProjectRelativePath, HotReloadSourcePathNormalizer.ProjectRelativePathComparer())
                .Select(file => file.Last());
            foreach (HotReloadRunFile file in lastReads)
            {
                if (file.UnappliedEdits.Count > 0)
                {
                    yield return new Refusal(
                        file.ProjectRelativePath,
                        string.Empty,
                        string.Join(" ", file.UnappliedEdits.Select(edit => ToSentence(edit, file.ProjectRelativePath))),
                        RefusalRank.WaitsForCompile);
                }
            }
        }

        // Why the path is taken off: these are the words of a warning, which has to name the file
        // itself, while the outcome does it here.
        private static string ToSentence(string unappliedEdit, string path)
        {
            string prefix = path + ": ";
            string text = unappliedEdit.StartsWith(prefix, StringComparison.Ordinal)
                ? unappliedEdit.Substring(prefix.Length)
                : unappliedEdit;
            return text.EndsWith(".", StringComparison.Ordinal) ? text : text + ".";
        }

        // Why in this order: a refusal of the whole file is the cause of the rows below it, a skipped
        // method often only follows from a failed one, and nobody can do more than compile about an
        // edit that waits for it.
        private static RefusalRank RankOf(HotReloadMethodOutcome method)
        {
            if (method.Method == HotReloadFileLevelFailureSummary.FileLevelMethodName)
            {
                return RefusalRank.WholeFile;
            }

            if (method.WorkerReason?.Code == HotReloadWorkerReasonCode.AddedMethodTypeNotIntroduced)
            {
                return RefusalRank.OnMissingType;
            }

            return method.Kind == HotReloadMethodOutcomeKind.Failed ? RefusalRank.Failed : RefusalRank.Skipped;
        }

        // Why the methods of a missing type only when there is nothing else: they are not live because
        // the type is not, which the file says in a text of its own, and counted beside it they would
        // look like further edits.
        private static Refusal[] OrderCauses(IEnumerable<Refusal> refusals)
        {
            Refusal[] ordered = refusals.OrderBy(refusal => refusal.Rank).ToArray();
            Refusal[] causes = ordered.Where(refusal => refusal.Rank != RefusalRank.OnMissingType).ToArray();
            return causes.Length > 0 ? causes : ordered;
        }

        private static IEnumerable<string> ListLivePaths(HotReloadOrchestratorResult result)
        {
            return result.Methods
                .Where(method => method.Kind == HotReloadMethodOutcomeKind.Patched
                    || method.Kind == HotReloadMethodOutcomeKind.Added
                    || method.Kind == HotReloadMethodOutcomeKind.AlreadyActive)
                .Where(method => !IsMessageUnityDoesNotCall(method))
                .Select(method => method.FilePath)
                .Concat(result.IntroducedTypes
                    .Where(type => type.Kind == HotReloadIntroducedTypeOutcomeKind.Introduced
                        || type.Kind == HotReloadIntroducedTypeOutcomeKind.AlreadyActive)
                    .Select(type => type.OwnerProjectRelativePath))
                .Where(path => !string.IsNullOrEmpty(path));
        }

        // Why the shim of a message found added: only the row of the run that adds it has the note.
        private static bool IsMessageUnityDoesNotCall(HotReloadMethodOutcome method)
        {
            return method.AddedMember == null
                ? method.LifecycleNote == HotReloadUnityMessageNotes.NotForwarded
                : HotReloadUnityMessageDetector.Classify(method.AddedMember.ShimMethod, out Type _)
                    == HotReloadUnityMessageDetector.Classification.NotForwarded;
        }

        // Why the first one in full and a count: the reason goes into every response until the file
        // is live, and each of the others shows up once this one is dealt with.
        private static string DescribeRefusals(IReadOnlyList<Refusal> refusals, bool isPartlyLive)
        {
            string reason = refusals[0].Describe();
            int others = refusals.Count - 1;
            if (others > 0)
            {
                reason += string.Format(
                    CultureInfo.InvariantCulture,
                    others == 1
                        ? " ({0} more edit of the file is not live.)"
                        : " ({0} more edits of the file are not live.)",
                    others);
            }

            return isPartlyLive ? reason + " " + PartlyLiveSentence : reason;
        }

        private static string DescribeHoldUp(IReadOnlyList<string> causes, IReadOnlyList<Refusal> ownRefusals)
        {
            if (causes.Count > 0)
            {
                return string.Format(CultureInfo.InvariantCulture, HeldBackFormat, ListNames(causes));
            }

            return ownRefusals.Count > 0
                ? DescribeRefusals(ownRefusals, isPartlyLive: false)
                : ReasonOfUnexplainedRefusal;
        }

        // Why these notes become warnings: they say that a method that went live will not run again
        // by itself, and nothing else tells somebody who only saved a file.
        private static IEnumerable<string> DescribeNotes(IReadOnlyList<HotReloadMethodOutcome> methods)
        {
            return NameMethodsPerText(
                methods.Where(method => !string.IsNullOrEmpty(method.LifecycleNote)
                    && !HotReloadUnityMessageNotes.IsUnityMessageNote(method.LifecycleNote)),
                method => method.LifecycleNote);
        }

        // Why one line per text: what there is to say about several methods is often the same.
        private static IEnumerable<string> NameMethodsPerText(
            IEnumerable<HotReloadMethodOutcome> methods,
            Func<HotReloadMethodOutcome, string> describe)
        {
            return methods
                .GroupBy(describe, method => method.Method, StringComparer.Ordinal)
                .Select(text => ListNames(text.Distinct().ToArray()) + ": " + text.Key);
        }

        private static string ListNames(IReadOnlyList<string> names)
        {
            string listed = string.Join(", ", names.Take(MaxNamesPerSentence));
            return names.Count <= MaxNamesPerSentence
                ? listed
                : string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} and {1} more",
                    listed,
                    names.Count - MaxNamesPerSentence);
        }

        private static HotReloadFailureKinds CollectFailureKinds(HotReloadOrchestratorResult result)
        {
            HotReloadFailureKinds kinds = HotReloadIntroducedTypeResponseSection.HoldsFailure(result.IntroducedTypes)
                ? HotReloadFailureKinds.Declaration
                : HotReloadFailureKinds.None;
            return result.Methods.Aggregate(kinds, (union, method) => union | method.FailureKinds);
        }

        private enum RefusalRank
        {
            WholeFile = 0,
            Failed = 1,
            Skipped = 2,
            WaitsForCompile = 3,
            OnMissingType = 4
        }

        private readonly struct Refusal
        {
            private readonly string _name;
            private readonly string _reason;

            internal Refusal(string path, string name, string reason, RefusalRank rank)
            {
                Path = path;
                Rank = rank;
                _name = name;
                // Why the path is shortened: the compiler names a file that does not parse by its full
                // path, and the reason goes into every response until the edit is live.
                _reason = string.IsNullOrEmpty(reason)
                    ? ReasonOfUnexplainedRefusal
                    : reason.Replace(System.IO.Path.GetFullPath(path), path);
            }

            internal string Path { get; }

            internal RefusalRank Rank { get; }

            internal string Describe()
            {
                return Rank == RefusalRank.WholeFile || Rank == RefusalRank.WaitsForCompile
                    ? _reason
                    : _name + ": " + _reason;
            }
        }
    }
}
