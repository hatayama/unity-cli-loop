using System;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Parses --track specs of the form <c>path:Type.member[.member...]</c> without touching Unity state.
    /// The type part is a simple name, the reserved word GameObject, or a bracketed reflection name
    /// <c>[Namespace.Outer+Inner, Assembly]</c>; brackets keep namespace dots apart from member dots.
    /// </summary>
    internal static class RecordingTrackSpecParser
    {
        internal const int MaxTracks = 8;
        internal const int MaxMemberDepth = 6;
        internal const string GameObjectTypeName = "GameObject";

        internal static RecordingTrackSpecListResult ParseAll(IReadOnlyList<string> texts)
        {
            if (texts == null || texts.Count == 0)
            {
                return RecordingTrackSpecListResult.Success(Array.Empty<RecordingTrackSpec>());
            }

            if (texts.Count > MaxTracks)
            {
                return RecordingTrackSpecListResult.Failure(
                    $"--track accepts at most {MaxTracks} specs; got {texts.Count}.");
            }

            List<RecordingTrackSpec> specs = new List<RecordingTrackSpec>(texts.Count);
            foreach (string text in texts)
            {
                RecordingTrackSpecParseResult parsed = Parse(text);
                if (parsed.Error != null)
                {
                    return RecordingTrackSpecListResult.Failure($"--track '{text}': {parsed.Error}");
                }

                specs.Add(parsed.Spec);
            }

            return RecordingTrackSpecListResult.Success(specs);
        }

        internal static RecordingTrackSpecParseResult Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return RecordingTrackSpecParseResult.Failure("the spec is empty.");
            }

            // Object names may contain dots but never a colon, so the first colon always ends the path.
            int colon = text.IndexOf(':');
            if (colon < 0)
            {
                return RecordingTrackSpecParseResult.Failure(
                    "expected '<path>:<Type>.<member>', but there is no ':'.");
            }

            string pathError = ParsePath(text.Substring(0, colon), out List<string> segments, out bool anchored);
            if (pathError != null)
            {
                return RecordingTrackSpecParseResult.Failure(pathError);
            }

            string rest = text.Substring(colon + 1);
            string typeError = ParseType(
                rest,
                out RecordingTrackTypeKind kind,
                out string typeName,
                out string assemblyName,
                out string memberText);
            if (typeError != null)
            {
                return RecordingTrackSpecParseResult.Failure(typeError);
            }

            string memberError = ParseMembers(memberText, out List<string> members);
            if (memberError != null)
            {
                return RecordingTrackSpecParseResult.Failure(memberError);
            }

            return RecordingTrackSpecParseResult.Success(
                new RecordingTrackSpec(text, segments, anchored, kind, typeName, assemblyName, members));
        }

        private static string ParsePath(string pathText, out List<string> segments, out bool anchored)
        {
            segments = new List<string>();
            anchored = pathText.StartsWith("/", StringComparison.Ordinal);
            string body = anchored ? pathText.Substring(1) : pathText;
            if (body.Length == 0)
            {
                return "the object path before ':' is empty.";
            }

            foreach (string segment in body.Split('/'))
            {
                if (segment.Length == 0)
                {
                    return $"the object path '{pathText}' has an empty segment.";
                }

                segments.Add(segment);
            }

            return null;
        }

        // memberText receives what follows the type, starting at its '.'.
        private static string ParseType(
            string rest,
            out RecordingTrackTypeKind kind,
            out string typeName,
            out string assemblyName,
            out string memberText)
        {
            kind = RecordingTrackTypeKind.SimpleName;
            typeName = null;
            assemblyName = null;
            memberText = null;
            if (rest.StartsWith("[", StringComparison.Ordinal))
            {
                kind = RecordingTrackTypeKind.QualifiedName;
                return ParseQualifiedType(rest, out typeName, out assemblyName, out memberText);
            }

            int dot = rest.IndexOf('.');
            typeName = dot < 0 ? rest : rest.Substring(0, dot);
            memberText = dot < 0 ? string.Empty : rest.Substring(dot);
            if (typeName.Length == 0)
            {
                return "the component type after ':' is empty.";
            }

            if (typeName == GameObjectTypeName)
            {
                kind = RecordingTrackTypeKind.GameObject;
            }

            return null;
        }

        private static string ParseQualifiedType(
            string rest,
            out string typeName,
            out string assemblyName,
            out string memberText)
        {
            typeName = null;
            assemblyName = null;
            memberText = null;
            int close = rest.IndexOf(']');
            if (close < 0)
            {
                // The usual cause is the CLI splitting --track on the comma inside [Type, Assembly].
                return "a bracketed type name needs a closing ']'. If it was cut at its comma, pass --track as "
                    + "a JSON array: '[\"path:[Namespace.Type, Assembly].member\"]'.";
            }

            string inside = rest.Substring(1, close - 1);
            int comma = inside.LastIndexOf(',');
            if (comma < 0)
            {
                return "a bracketed type name needs its assembly: [Namespace.Type, AssemblyName].";
            }

            typeName = inside.Substring(0, comma).Trim();
            assemblyName = inside.Substring(comma + 1).Trim();
            if (typeName.Length == 0)
            {
                return "the bracketed type name is empty.";
            }

            if (assemblyName.Length == 0)
            {
                return "the bracketed assembly name is empty.";
            }

            memberText = rest.Substring(close + 1);
            if (memberText.Length > 0 && memberText[0] != '.')
            {
                return "expected '.' and a member after the bracketed type name.";
            }

            return null;
        }

        // memberText is empty or starts with '.'.
        private static string ParseMembers(string memberText, out List<string> members)
        {
            members = new List<string>();
            if (memberText.Length <= 1)
            {
                return "no member to read after the type; add '.<field or property>'.";
            }

            foreach (string member in memberText.Substring(1).Split('.'))
            {
                if (member.Length == 0)
                {
                    return "the member chain has an empty member.";
                }

                members.Add(member);
            }

            if (members.Count > MaxMemberDepth)
            {
                return $"the member chain may have at most {MaxMemberDepth} members; got {members.Count}.";
            }

            return null;
        }
    }
}
