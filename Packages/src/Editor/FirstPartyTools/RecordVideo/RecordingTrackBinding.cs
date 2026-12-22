using System;
using System.Collections.Generic;
using System.Reflection;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// What kind of scalar a track ends in; decides how values are summarized and written.
    /// </summary>
    internal enum RecordingTrackValueKind
    {
        Integer,
        Number,
        Bool,
        Enum,
        String
    }

    /// <summary>
    /// A spec whose type and member chain were checked against metadata: what to read on every captured frame.
    /// Every step is a field or an allowlisted engine property, so reading it runs no project code.
    /// </summary>
    internal sealed class RecordingTrackBinding
    {
        internal RecordingTrackBinding(
            RecordingTrackSpec spec,
            Type targetType,
            IReadOnlyList<MemberInfo> steps,
            RecordingTrackValueKind valueKind)
        {
            Spec = spec;
            TargetType = targetType;
            Steps = steps;
            ValueKind = valueKind;
        }

        internal RecordingTrackSpec Spec { get; }

        /// <summary>The component type, or GameObject itself.</summary>
        internal Type TargetType { get; }

        /// <summary>One FieldInfo or PropertyInfo per member of the spec, in order.</summary>
        internal IReadOnlyList<MemberInfo> Steps { get; }

        internal RecordingTrackValueKind ValueKind { get; }

        internal bool TargetsGameObject => TargetType == typeof(UnityEngine.GameObject);
    }

    /// <summary>
    /// Either a binding or the reason the spec cannot be read.
    /// </summary>
    internal sealed class RecordingTrackBindingResult
    {
        private RecordingTrackBindingResult(RecordingTrackBinding binding, string error)
        {
            Binding = binding;
            Error = error;
        }

        internal RecordingTrackBinding Binding { get; }

        internal string Error { get; }

        internal static RecordingTrackBindingResult Success(RecordingTrackBinding binding)
        {
            return new RecordingTrackBindingResult(binding, null);
        }

        internal static RecordingTrackBindingResult Failure(string error)
        {
            return new RecordingTrackBindingResult(null, error);
        }
    }
}
