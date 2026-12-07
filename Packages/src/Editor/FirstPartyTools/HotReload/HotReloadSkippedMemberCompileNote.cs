using System;
using System.Collections.Generic;
using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Extracts unresolved member and type names from shim compile errors and matches them to
    /// the members skipped and the types refused by the same hot-reload run.
    /// </summary>
    internal static class HotReloadSkippedMemberCompileNote
    {
        private const string Cs1061Prefix = "CS1061:";
        private const string Cs0117Prefix = "CS0117:";
        private const string Cs0103Prefix = "CS0103:";
        private const string DefinitionForMarker = "does not contain a definition for '";
        private const string NameMarker = "The name '";
        private const string Cs0246Prefix = "CS0246:";
        private const string Cs0234Prefix = "CS0234:";
        private const string Cs0426Prefix = "CS0426:";
        private const string TypeNameMarker = "The type or namespace name '";
        private const string NestedTypeNameMarker = "The type name '";

        internal static string[] ExtractUnresolvedMemberNames(IReadOnlyList<string> errorMessages)
        {
            Debug.Assert(errorMessages != null, "errorMessages must not be null.");

            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            List<string> names = new List<string>();
            for (int index = 0; index < errorMessages.Count; index++)
            {
                string error = errorMessages[index];
                if (string.IsNullOrEmpty(error))
                {
                    continue;
                }

                string name = ExtractNameFromDiagnostic(error);
                if (name == null || !seen.Add(name))
                {
                    continue;
                }

                names.Add(name);
            }

            return names.ToArray();
        }

        internal static string FindSkippedMemberNote(string unresolvedName, TransformWorkerSkippedDto[] skipped)
        {
            Debug.Assert(unresolvedName != null, "unresolvedName must not be null.");

            if (skipped == null)
            {
                return null;
            }

            for (int index = 0; index < skipped.Length; index++)
            {
                TransformWorkerSkippedDto row = skipped[index];
                if (row == null || string.IsNullOrEmpty(row.method))
                {
                    continue;
                }

                string simpleName = ExtractSimpleMethodName(row.method);
                if (MatchesUnresolvedName(simpleName, unresolvedName))
                {
                    return HotReloadWorkerReasonText.Render(row.reason);
                }
            }

            return null;
        }

        internal static string AppendNotes(
            string composedMessage,
            IReadOnlyList<string> errorMessages,
            HotReloadCompileFailureNoteSources noteSources)
        {
            Debug.Assert(composedMessage != null, "composedMessage must not be null.");
            Debug.Assert(noteSources != null, "noteSources must not be null.");

            string[] unresolvedNames = ExtractUnresolvedMemberNames(errorMessages);
            string message = composedMessage;
            for (int index = 0; index < unresolvedNames.Length; index++)
            {
                string unresolvedName = unresolvedNames[index];
                string reason = FindSkippedMemberNote(unresolvedName, noteSources.SkippedMembers);
                if (reason == null)
                {
                    continue;
                }

                message += "\n" + string.Format(
                    HotReloadConstants.SkippedMemberCompileFailureNoteFormat,
                    unresolvedName,
                    reason);
            }

            return AppendRefusedTypeNotes(message, errorMessages, noteSources.RefusedIntroducedTypes);
        }

        /// <summary>
        /// The type name a refused declaration leaves unresolved: the last segment of the metadata
        /// name, whichever separator nests it, without the generic arity.
        /// </summary>
        internal static string ExtractSimpleTypeName(string metadataName)
        {
            Debug.Assert(metadataName != null, "metadataName must not be null.");

            int start = metadataName.LastIndexOfAny(new[] { '.', '/', '+' }) + 1;
            int backtick = metadataName.IndexOf('`', start);
            int end = backtick >= 0 ? backtick : metadataName.Length;
            return metadataName.Substring(start, end - start);
        }

        private static string AppendRefusedTypeNotes(
            string message,
            IReadOnlyList<string> errorMessages,
            IReadOnlyList<HotReloadRefusedIntroducedType> refusedTypes)
        {
            if (refusedTypes.Count == 0 || errorMessages == null)
            {
                return message;
            }

            HashSet<string> unresolvedTypeNames = ExtractUnresolvedTypeNames(errorMessages);
            for (int index = 0; index < refusedTypes.Count; index++)
            {
                HotReloadRefusedIntroducedType refused = refusedTypes[index];
                string simpleName = ExtractSimpleTypeName(refused.MetadataName);
                // Why remove on match: two refusals of one simple name would repeat the same note.
                if (!unresolvedTypeNames.Remove(simpleName))
                {
                    continue;
                }

                message += "\n" + string.Format(
                    HotReloadConstants.RefusedIntroducedTypeCompileFailureNoteFormat,
                    simpleName,
                    refused.NoticeText);
            }

            return message;
        }

        // Why separate from member names: a member note and a type note of one name would
        // otherwise match each other's rows.
        private static HashSet<string> ExtractUnresolvedTypeNames(IReadOnlyList<string> errorMessages)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 0; index < errorMessages.Count; index++)
            {
                string error = errorMessages[index];
                string name = string.IsNullOrEmpty(error) ? null : ExtractTypeNameFromDiagnostic(error);
                if (name == null)
                {
                    continue;
                }

                // CS0246 quotes a generic reference with its arguments ('Pool<int>').
                int angle = name.IndexOf('<');
                names.Add(angle >= 0 ? name.Substring(0, angle) : name);
            }

            return names;
        }

        private static string ExtractTypeNameFromDiagnostic(string error)
        {
            if (error.StartsWith(Cs0246Prefix, StringComparison.Ordinal)
                || error.StartsWith(Cs0234Prefix, StringComparison.Ordinal))
            {
                return ExtractQuotedNameAfter(error, TypeNameMarker);
            }

            // CS0426 is what a reference to a refused type nested in a compiled type fails with.
            if (error.StartsWith(Cs0426Prefix, StringComparison.Ordinal))
            {
                return ExtractQuotedNameAfter(error, NestedTypeNameMarker);
            }

            // A static member access binds the type name as an expression, so a refused type
            // fails with CS0103 and a refused nested type with CS0117 instead of the type errors.
            if (error.StartsWith(Cs0103Prefix, StringComparison.Ordinal)
                || error.StartsWith(Cs0117Prefix, StringComparison.Ordinal))
            {
                return ExtractNameFromDiagnostic(error);
            }

            return null;
        }

        private static string ExtractNameFromDiagnostic(string error)
        {
            if (error.StartsWith(Cs1061Prefix, StringComparison.Ordinal)
                || error.StartsWith(Cs0117Prefix, StringComparison.Ordinal))
            {
                return ExtractQuotedNameAfter(error, DefinitionForMarker);
            }

            if (error.StartsWith(Cs0103Prefix, StringComparison.Ordinal))
            {
                return ExtractQuotedNameAfter(error, NameMarker);
            }

            return null;
        }

        private static string ExtractQuotedNameAfter(string error, string marker)
        {
            int markerIndex = error.IndexOf(marker, StringComparison.Ordinal);
            if (markerIndex < 0)
            {
                return null;
            }

            int nameStart = markerIndex + marker.Length;
            int nameEnd = error.IndexOf('\'', nameStart);
            if (nameEnd <= nameStart)
            {
                return null;
            }

            return error.Substring(nameStart, nameEnd - nameStart);
        }

        private static bool MatchesUnresolvedName(string simpleName, string unresolvedName)
        {
            if (string.Equals(simpleName, unresolvedName, StringComparison.Ordinal))
            {
                return true;
            }

            // Why get_/set_ only: CS1061 names the property, while the skipped row labels
            // the accessor (get_X / set_X). Get_X and getX are not accessors.
            if (simpleName.StartsWith("get_", StringComparison.Ordinal)
                || simpleName.StartsWith("set_", StringComparison.Ordinal))
            {
                return string.Equals(simpleName.Substring(4), unresolvedName, StringComparison.Ordinal);
            }

            return false;
        }

        private static string ExtractSimpleMethodName(string methodLabel)
        {
            // Why clip before ` or (: a qualified parameter type such as System.String
            // contains dots that must not become the simple-name start.
            int nameEnd = methodLabel.Length;
            int backtick = methodLabel.IndexOf('`');
            if (backtick >= 0)
            {
                nameEnd = backtick;
            }

            int paren = methodLabel.IndexOf('(');
            if (paren >= 0 && paren < nameEnd)
            {
                nameEnd = paren;
            }

            int lastDot = nameEnd > 0 ? methodLabel.LastIndexOf('.', nameEnd - 1) : -1;
            int start = lastDot >= 0 ? lastDot + 1 : 0;
            return methodLabel.Substring(start, nameEnd - start);
        }
    }
}
