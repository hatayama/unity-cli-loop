using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// How the type part of a --track spec names the thing to read from.
    /// </summary>
    internal enum RecordingTrackTypeKind
    {
        SimpleName,
        GameObject,
        QualifiedName
    }

    /// <summary>
    /// One parsed --track spec: which object (path), which component (type) and which value (member chain).
    /// Immutable; built only by <see cref="RecordingTrackSpecParser"/>.
    /// </summary>
    internal sealed class RecordingTrackSpec
    {
        internal RecordingTrackSpec(
            string text,
            IReadOnlyList<string> pathSegments,
            bool isPathAnchored,
            RecordingTrackTypeKind typeKind,
            string typeName,
            string assemblyName,
            IReadOnlyList<string> members)
        {
            Text = text;
            PathSegments = pathSegments;
            IsPathAnchored = isPathAnchored;
            TypeKind = typeKind;
            TypeName = typeName;
            AssemblyName = assemblyName;
            Members = members;
        }

        /// <summary>The spec exactly as the caller wrote it.</summary>
        internal string Text { get; }

        internal IReadOnlyList<string> PathSegments { get; }

        /// <summary>True when the first path segment must be a scene root.</summary>
        internal bool IsPathAnchored { get; }

        internal RecordingTrackTypeKind TypeKind { get; }

        /// <summary>Simple name, reflection full name, or "GameObject".</summary>
        internal string TypeName { get; }

        /// <summary>Assembly simple name of a qualified type; null otherwise.</summary>
        internal string AssemblyName { get; }

        internal IReadOnlyList<string> Members { get; }
    }

    /// <summary>
    /// Either a parsed spec or the reason it could not be parsed.
    /// </summary>
    internal sealed class RecordingTrackSpecParseResult
    {
        private RecordingTrackSpecParseResult(RecordingTrackSpec spec, string error)
        {
            Spec = spec;
            Error = error;
        }

        internal RecordingTrackSpec Spec { get; }

        internal string Error { get; }

        internal static RecordingTrackSpecParseResult Success(RecordingTrackSpec spec)
        {
            return new RecordingTrackSpecParseResult(spec, null);
        }

        internal static RecordingTrackSpecParseResult Failure(string error)
        {
            return new RecordingTrackSpecParseResult(null, error);
        }
    }

    /// <summary>
    /// Either every spec of a --track value parsed, or the first reason one could not be.
    /// </summary>
    internal sealed class RecordingTrackSpecListResult
    {
        private RecordingTrackSpecListResult(IReadOnlyList<RecordingTrackSpec> specs, string error)
        {
            Specs = specs;
            Error = error;
        }

        internal IReadOnlyList<RecordingTrackSpec> Specs { get; }

        internal string Error { get; }

        internal static RecordingTrackSpecListResult Success(IReadOnlyList<RecordingTrackSpec> specs)
        {
            return new RecordingTrackSpecListResult(specs, null);
        }

        internal static RecordingTrackSpecListResult Failure(string error)
        {
            return new RecordingTrackSpecListResult(null, error);
        }
    }
}
