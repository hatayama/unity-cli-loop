using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What a run says about the members a file no longer declares: which methods the game goes on
    /// calling, and which members are merely still present. Neither names a gated signature-change
    /// replacement, which has a row of its own.
    /// </summary>
    internal static class HotReloadRemovedMembersWarning
    {
        // Format: comma-separated removed member names.
        internal const string StillPresentFormat =
            "Removed members stay present in the compiled assembly until 'uloop compile'; "
            + "edited bodies no longer call them: {0}.";

        // Format: comma-separated method labels. Why not among the removed members above: those are
        // merely still present, while the game behaves as if these were never removed.
        private const string StillCalledFormat =
            "Removed methods the game goes on calling until 'uloop compile': {0}.";

        // Format: count of removed members, then the comma-separated names (ordinal).
        // Why a line of its own rather than the full warning again: the full text reappears on
        // every run until 'uloop compile', and a reader who already acted on it reads the reprint
        // as news, which buries the warnings the run produced for the first time.
        internal const string StillPresentAgainFormat =
            "Continuing from an earlier run: the same {0} removed member(s) are still in the "
            + "compiled assembly and still uncalled by the edited bodies ({1}); 'uloop compile' "
            + "is what removes them.";

        /// <summary>
        /// The labels of the removed methods the game goes on calling, in the order the worker listed
        /// them: Unity calls its messages, and compiled code calls an override through its base class.
        /// </summary>
        /// <remarks>
        /// Those of a partial type are missing, as the worker cannot tell a removed method of one from a
        /// method in another file of the type. They are named as merely still present.
        /// </remarks>
        internal static IReadOnlyList<string> ListStillCalledMethods(
            TransformWorkerRemovedMethodSignatureDto[] removedMethodSignatures,
            IReadOnlyCollection<string> gatedReplacementMethodKeys)
        {
            return (removedMethodSignatures ?? Array.Empty<TransformWorkerRemovedMethodSignatureDto>())
                .Where(signature => IsStillCalled(signature)
                    && !gatedReplacementMethodKeys.Contains(BuildSignatureKey(signature)))
                .Select(signature => HotReloadMethodKeys.FormatMethodLabelParts(
                    new HotReloadMetadataTypeName(signature.typeMetadataName),
                    signature.methodName,
                    signature.parameterTypeFullNames,
                    signature.genericArity))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }

        internal static string FormatStillCalledWarning(IReadOnlyList<string> methodLabels)
        {
            Debug.Assert(methodLabels != null, "methodLabels must not be null.");
            Debug.Assert(methodLabels.Count > 0, "methodLabels must not be empty.");

            return string.Format(
                CultureInfo.InvariantCulture,
                StillCalledFormat,
                string.Join(", ", methodLabels));
        }

        /// <summary>
        /// The names of the removed members this run reports as merely still present for one file, in
        /// the order the worker listed them. Empty when the file has none left to report after the
        /// gate.
        /// </summary>
        internal static IReadOnlyList<string> SelectDisplayedRemovedMemberNames(
            TransformWorkerRemovedMemberDto[] removedMembers,
            TransformWorkerRemovedMethodSignatureDto[] removedMethodSignatures,
            IReadOnlyCollection<string> gatedReplacementMethodKeys)
        {
            if (removedMembers == null || removedMembers.Length == 0)
            {
                return Array.Empty<string>();
            }

            HashSet<string> gatedKeys = new HashSet<string>(
                gatedReplacementMethodKeys ?? Array.Empty<string>(),
                StringComparer.Ordinal);
            List<string> names = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (TransformWorkerRemovedMemberDto removed in removedMembers)
            {
                if (removed == null || string.IsNullOrEmpty(removed.name) || !seen.Add(removed.name))
                {
                    continue;
                }

                if (removed.kind == HotReloadConstants.RemovedMemberKindMethod
                    && IsMethodNameReportedElsewhere(
                        removed.name,
                        removedMethodSignatures,
                        gatedKeys))
                {
                    continue;
                }

                names.Add(removed.name);
            }

            return names;
        }

        /// <summary>The full warning, which every run that changes the reported set prints.</summary>
        internal static string FormatRemovedMembersWarning(IReadOnlyList<string> displayedNames)
        {
            Debug.Assert(displayedNames != null, "displayedNames must not be null.");
            Debug.Assert(displayedNames.Count > 0, "displayedNames must not be empty.");

            return string.Format(
                StillPresentFormat,
                string.Join(", ", displayedNames));
        }

        // Why the names are sorted here and not in the full warning: the continuation line stands
        // for a set, so two runs that list the same members in a different order must read the
        // same. The full warning reports this run's own listing order.
        internal static string FormatContinuingRemovedMembersWarning(IReadOnlyList<string> displayedNames)
        {
            Debug.Assert(displayedNames != null, "displayedNames must not be null.");
            Debug.Assert(displayedNames.Count > 0, "displayedNames must not be empty.");

            List<string> sortedNames = new List<string>(displayedNames);
            sortedNames.Sort(StringComparer.Ordinal);
            return string.Format(
                CultureInfo.InvariantCulture,
                StillPresentAgainFormat,
                sortedNames.Count,
                string.Join(", ", sortedNames));
        }

        // Why signature keys, not simple names: a gated replacement and a real deletion can
        // share a method name across types in the same file. Name-only suppression would
        // drop the deletion warning (fail-open).
        private static bool IsMethodNameReportedElsewhere(
            string methodName,
            TransformWorkerRemovedMethodSignatureDto[] removedMethodSignatures,
            HashSet<string> gatedReplacementMethodKeys)
        {
            if (removedMethodSignatures == null)
            {
                return false;
            }

            bool sawSignature = false;
            foreach (TransformWorkerRemovedMethodSignatureDto signature in removedMethodSignatures)
            {
                if (signature == null || signature.methodName != methodName)
                {
                    continue;
                }

                sawSignature = true;
                if (!IsStillCalled(signature)
                    && !gatedReplacementMethodKeys.Contains(BuildSignatureKey(signature)))
                {
                    return false;
                }
            }

            return sawSignature;
        }

        private static bool IsStillCalled(TransformWorkerRemovedMethodSignatureDto signature)
        {
            return signature.isOverride
                || (signature.isMonoBehaviourInstanceMethod
                    && HotReloadUnityMessageNames.IsKnownMessage(signature.methodName));
        }

        private static string BuildSignatureKey(TransformWorkerRemovedMethodSignatureDto signature)
        {
            return HotReloadMethodKeys.BuildMethodKeyParts(
                signature.typeMetadataName,
                signature.methodName,
                signature.parameterTypeFullNames,
                signature.genericArity);
        }
    }
}
