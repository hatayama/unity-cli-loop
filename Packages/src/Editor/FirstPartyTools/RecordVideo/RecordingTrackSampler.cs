using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads every track once per captured frame. A track stays bound to the object it found until that
    /// object is destroyed, so renaming or reparenting does not lose it. Values from fields are only
    /// null-checked by reference (or Unity's null for engine objects); no Equals, GetHashCode, ToString or
    /// other overridable member is called on them, so project code never runs from here.
    /// </summary>
    internal sealed class RecordingTrackSampler
    {
        internal const int MaxStringLength = 120;
        internal const int MaxErrorLength = 200;

        private readonly IReadOnlyList<RecordingTrackBinding> _bindings;
        private readonly RecordingTrackSpec[] _specs;
        private readonly RecordingTrackObjectLocator _locator;
        private readonly Func<MemberInfo, object, object> _readMember;
        private readonly GameObject[] _boundObjects;
        private readonly UnityEngine.Object[] _boundTargets;
        private readonly bool[] _pending;
        private readonly GameObject[] _firstMatch;
        private readonly int[] _matchCount;
        private readonly List<Component> _components = new List<Component>();

        /// <param name="readMember">Reads one step; null uses reflection. Tests inject failures through it.</param>
        internal RecordingTrackSampler(
            IReadOnlyList<RecordingTrackBinding> bindings,
            RecordingTrackObjectLocator locator,
            Func<MemberInfo, object, object> readMember)
        {
            _bindings = bindings ?? throw new ArgumentNullException(nameof(bindings));
            _locator = locator ?? throw new ArgumentNullException(nameof(locator));
            _readMember = readMember ?? ReadMember;
            int count = bindings.Count;
            _specs = new RecordingTrackSpec[count];
            for (int i = 0; i < count; i++)
            {
                _specs[i] = bindings[i].Spec;
            }

            _boundObjects = new GameObject[count];
            _boundTargets = new UnityEngine.Object[count];
            _pending = new bool[count];
            _firstMatch = new GameObject[count];
            _matchCount = new int[count];
        }

        internal int Count => _bindings.Count;

        /// <summary>
        /// Null when every track can start; otherwise why one cannot. Objects that do not exist yet are fine,
        /// but a path or component that is already ambiguous would be ambiguous on every frame.
        /// </summary>
        internal string FindStartProblem()
        {
            RecordingTrackSlot[] slots = Sample();
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].State == RecordingTrackSlotState.Ambiguous)
                {
                    return $"--track '{_specs[i].Text}': {DescribeAmbiguity(i)}";
                }
            }

            return null;
        }

        internal RecordingTrackSlot[] Sample()
        {
            RecordingTrackSlot[] slots = new RecordingTrackSlot[_bindings.Count];
            string lookupError = LocateUnbound();
            for (int i = 0; i < slots.Length; i++)
            {
                slots[i] = lookupError != null && _pending[i]
                    ? RecordingTrackSlot.WithError(lookupError)
                    : SampleOne(i);
            }

            return slots;
        }

        private string LocateUnbound()
        {
            bool any = false;
            for (int i = 0; i < _boundObjects.Length; i++)
            {
                // Unity null: the object was destroyed, so the path is searched again.
                _pending[i] = _boundObjects[i] == null;
                any |= _pending[i];
            }

            if (!any)
            {
                return null;
            }

            try
            {
                _locator.Locate(_specs, _pending, _firstMatch, _matchCount);
                return null;
            }
            catch (Exception exception)
            {
                return Bound(exception.GetBaseException().Message, MaxErrorLength);
            }
        }

        private RecordingTrackSlot SampleOne(int index)
        {
            try
            {
                RecordingTrackSlotState bindState = Bind(index);
                if (bindState != RecordingTrackSlotState.Value)
                {
                    return RecordingTrackSlot.WithIssue(bindState);
                }

                return ReadChain(_bindings[index], _boundTargets[index]);
            }
            catch (Exception exception)
            {
                return RecordingTrackSlot.WithError(Bound(exception.GetBaseException().Message, MaxErrorLength));
            }
        }

        private RecordingTrackSlotState Bind(int index)
        {
            if (_pending[index])
            {
                if (_matchCount[index] == 0)
                {
                    return RecordingTrackSlotState.Missing;
                }

                if (_matchCount[index] > 1)
                {
                    return RecordingTrackSlotState.Ambiguous;
                }

                _boundObjects[index] = _firstMatch[index];
                _boundTargets[index] = null;
            }

            if (_boundTargets[index] != null)
            {
                return RecordingTrackSlotState.Value;
            }

            return BindTarget(index);
        }

        // The object stays pinned while its component is missing, so a replacement component on it is picked up.
        private RecordingTrackSlotState BindTarget(int index)
        {
            RecordingTrackBinding binding = _bindings[index];
            GameObject gameObject = _boundObjects[index];
            if (binding.TargetsGameObject)
            {
                _boundTargets[index] = gameObject;
                return RecordingTrackSlotState.Value;
            }

            _components.Clear();
            gameObject.GetComponents(binding.TargetType, _components);
            int found = _components.Count;
            Component component = found == 1 ? _components[0] : null;
            _components.Clear();
            if (found == 0)
            {
                return RecordingTrackSlotState.Missing;
            }

            if (found > 1)
            {
                return RecordingTrackSlotState.Ambiguous;
            }

            _boundTargets[index] = component;
            return RecordingTrackSlotState.Value;
        }

        private RecordingTrackSlot ReadChain(RecordingTrackBinding binding, object target)
        {
            object current = target;
            foreach (MemberInfo step in binding.Steps)
            {
                if (IsNull(current))
                {
                    return RecordingTrackSlot.WithIssue(RecordingTrackSlotState.Null);
                }

                current = _readMember(step, current);
            }

            if (IsNull(current))
            {
                return RecordingTrackSlot.WithIssue(RecordingTrackSlotState.Null);
            }

            return RecordingTrackSlot.WithValue(ToSlotValue(binding.ValueKind, current));
        }

        // Reference check first so no overloaded operator or Equals of a project type is reached; engine objects
        // then get Unity's destroyed-object check, which is engine code.
        private static bool IsNull(object value)
        {
            if (ReferenceEquals(value, null))
            {
                return true;
            }

            return value is UnityEngine.Object engineObject && engineObject == null;
        }

        private static object ReadMember(MemberInfo member, object target)
        {
            if (member is FieldInfo field)
            {
                return field.GetValue(target);
            }

            return ((PropertyInfo)member).GetValue(target);
        }

        private static object ToSlotValue(RecordingTrackValueKind kind, object value)
        {
            switch (kind)
            {
                case RecordingTrackValueKind.Integer:
                    return ToInteger(value);
                case RecordingTrackValueKind.Enum:
                    return FormatEnum(value);
                case RecordingTrackValueKind.String:
                    return Bound((string)value, MaxStringLength);
                default:
                    return value;
            }
        }

        private static object ToInteger(object value)
        {
            if (value is ulong unsigned)
            {
                return unsigned > long.MaxValue ? (object)unsigned : (long)unsigned;
            }

            return Convert.ToInt64(value, CultureInfo.InvariantCulture);
        }

        // The runtime type is checked before Enum.ToString so a boxed value of another type is never formatted.
        private static string FormatEnum(object value)
        {
            Type type = value.GetType();
            if (!type.IsEnum)
            {
                throw new InvalidOperationException($"expected an enum value but read {type.Name}.");
            }

            return Bound(Enum.Format(type, value, "G"), MaxStringLength);
        }

        private static string Bound(string text, int maxLength)
        {
            if (text == null || text.Length <= maxLength)
            {
                return text;
            }

            return text.Substring(0, maxLength);
        }

        private string DescribeAmbiguity(int index)
        {
            if (_matchCount[index] > 1)
            {
                return $"several objects are at path '{string.Join("/", _specs[index].PathSegments)}'.";
            }

            return $"the object has more than one {_bindings[index].TargetType.Name} component.";
        }
    }
}
