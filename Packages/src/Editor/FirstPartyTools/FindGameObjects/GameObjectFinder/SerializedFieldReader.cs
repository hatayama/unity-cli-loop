using System;

using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads the Inspector-visible fields of one component as JSON. Lists, nested fields and deep values are cut at
    /// fixed limits, so a component with hundreds of nested values does not fill the answer. One instance reads one
    /// component, because the limits are counted over all of its fields.
    /// </summary>
    internal sealed class SerializedFieldReader
    {
        internal const int MaxItems = 10;
        // Deep enough to show the target, the method and the arguments of a wired UnityEvent.
        internal const int MaxDepth = 5;
        internal const int MaxValuesPerField = 50;
        // Once the fields read so far hold this many nested values, each further field shows only its first one.
        // Every module of a ParticleSystem then still tells whether it is enabled.
        internal const int FullFieldsUntil = 100;
        // Shallower than MaxDepth, because every value of a particle module carries two curves it rarely uses.
        internal const int MaxDepthOfCurves = 2;

        private const string OmittedNote = "Cut. Read the rest with execute-dynamic-code.";

        private readonly Type _componentType;
        private readonly string[] _missingClasses;
        private int _componentValues;
        private int _fieldValuesLeft;
        private int _depth;
        private bool _isCut;
        private bool _mayMissClass;

        /// <param name="componentType">The C# type of the component.</param>
        /// <param name="missingClasses">The classes that managed references of the component name but that do not exist.</param>
        internal SerializedFieldReader(Type componentType, string[] missingClasses)
        {
            Debug.Assert(componentType != null, "componentType must not be null");
            Debug.Assert(missingClasses != null, "missingClasses must not be null");

            _componentType = componentType;
            _missingClasses = missingClasses;
        }

        internal ComponentPropertyInfo Read(SerializedProperty property)
        {
            _fieldValuesLeft = _componentValues < FullFieldsUntil ? MaxValuesPerField : 1;
            _isCut = false;
            _mayMissClass = false;
            JToken value = ReadValue(property, SerializedFieldTypes.FindField(_componentType, property.name));
            return new ComponentPropertyInfo
            {
                Name = property.displayName,
                Type = DescribeType(property),
                Value = value is JValue single ? single.Value : value,
                Omitted = DescribeOmitted()
            };
        }

        private JToken ReadValue(SerializedProperty property, Type fieldType)
        {
            JToken scalar = SerializedScalarReader.TryRead(property, fieldType);
            if (scalar != null)
            {
                return scalar;
            }

            bool isUnsetReference = property.propertyType == SerializedPropertyType.ManagedReference
                && property.managedReferenceValue == null;
            if (isUnsetReference)
            {
                return ReadUnsetManagedReference();
            }

            int maxDepth = property.propertyType == SerializedPropertyType.AnimationCurve ? MaxDepthOfCurves : MaxDepth;
            if (_depth >= maxDepth)
            {
                _isCut = true;
                return new JValue($"<{DescribeType(property)}: not opened>");
            }

            _depth++;
            JToken parts = ReadParts(property, fieldType);
            _depth--;
            return parts;
        }

        // Unity hands out null and the same id for a reference that is unset and for one whose class is missing, and
        // tells only for the whole component that there are some of the second kind.
        private JToken ReadUnsetManagedReference()
        {
            if (_missingClasses.Length == 0)
            {
                return JValue.CreateNull();
            }

            _mayMissClass = true;
            return new JValue("<unset, or its class is missing>");
        }

        private string DescribeOmitted()
        {
            if (!_mayMissClass)
            {
                return _isCut ? OmittedNote : null;
            }

            string missing = "The component holds data of classes that no longer exist: "
                + $"{string.Join(", ", _missingClasses)}. Unity does not tell in which fields.";
            return _isCut ? $"{OmittedNote} {missing}" : missing;
        }

        private JToken ReadParts(SerializedProperty property, Type fieldType)
        {
            switch (property.propertyType)
            {
                case SerializedPropertyType.AnimationCurve:
                    return ReadCurve(property.animationCurveValue);
                case SerializedPropertyType.Gradient:
                    return ReadGradient(property.gradientValue);
                case SerializedPropertyType.ManagedReference:
                    Type concreteType = property.managedReferenceValue.GetType();
                    return new JObject
                    {
                        ["type"] = concreteType.ToString(),
                        ["fields"] = ReadFields(property, concreteType)
                    };
                case SerializedPropertyType.Generic when property.isFixedBuffer:
                    return ReadItems(
                        property.fixedBufferSize,
                        i => ReadValue(property.GetFixedBufferElementAtIndex(i), null));
                case SerializedPropertyType.Generic when property.isArray:
                    Type elementType = SerializedFieldTypes.FindElement(fieldType);
                    return ReadItems(
                        property.arraySize,
                        i => ReadValue(property.GetArrayElementAtIndex(i), elementType));
                case SerializedPropertyType.Generic:
                    return ReadFields(property, fieldType);
                default:
                    _isCut = true;
                    return new JValue($"<{property.type}: cannot be read>");
            }
        }

        private JObject ReadFields(SerializedProperty owner, Type ownerType)
        {
            JObject fields = new();
            int skipped = 0;
            SerializedProperty child = owner.Copy();
            bool hasNext = child.NextVisible(true);
            while (hasNext && child.depth > owner.depth)
            {
                if (TryTakeValue())
                {
                    fields[GetFieldName(child)] = ReadValue(child, SerializedFieldTypes.FindField(ownerType, child.name));
                }
                else
                {
                    skipped++;
                }

                hasNext = child.NextVisible(false);
            }

            if (skipped > 0)
            {
                fields["..."] = $"{skipped} more";
            }

            return fields;
        }

        // The count is always the real one, so a shorter items list shows by itself that it is cut.
        private JObject ReadItems(int count, Func<int, JToken> readItem)
        {
            JArray items = new();
            for (int i = 0; i < count && i < MaxItems && TryTakeValue(); i++)
            {
                items.Add(readItem(i));
            }

            _isCut |= items.Count < count;
            return new JObject { ["count"] = count, ["items"] = items };
        }

        private JObject ReadCurve(AnimationCurve curve)
        {
            Keyframe[] keys = curve.keys;
            return new JObject
            {
                ["keys"] = ReadItems(keys.Length, i => UnityValueJson.TryConvert(keys[i])),
                ["preWrapMode"] = curve.preWrapMode.ToString(),
                ["postWrapMode"] = curve.postWrapMode.ToString()
            };
        }

        // Not limited: a gradient never holds more than eight keys of each kind.
        private static JObject ReadGradient(Gradient gradient)
        {
            JArray colorKeys = new();
            foreach (GradientColorKey key in gradient.colorKeys)
            {
                colorKeys.Add(new JObject { ["color"] = UnityValueJson.TryConvert(key.color), ["time"] = key.time });
            }

            JArray alphaKeys = new();
            foreach (GradientAlphaKey key in gradient.alphaKeys)
            {
                alphaKeys.Add(new JObject { ["alpha"] = key.alpha, ["time"] = key.time });
            }

            return new JObject
            {
                ["mode"] = gradient.mode.ToString(),
                ["colorKeys"] = colorKeys,
                ["alphaKeys"] = alphaKeys
            };
        }

        private bool TryTakeValue()
        {
            if (_fieldValuesLeft == 0)
            {
                _isCut = true;
                return false;
            }

            _fieldValuesLeft--;
            _componentValues++;
            return true;
        }

        private static string DescribeType(SerializedProperty property)
        {
            if (property.propertyType != SerializedPropertyType.Generic)
            {
                return property.propertyType.ToString();
            }

            return property.isArray ? DescribeElementType(property.arrayElementType) + "[]" : property.type;
        }

        // Unity writes an object reference as "PPtr<$Material>" and a managed one as "managedReference<Name>".
        private static string DescribeElementType(string elementType)
        {
            if (elementType.StartsWith("managedReference<", StringComparison.Ordinal))
            {
                return nameof(SerializedPropertyType.ManagedReference);
            }

            const string referencePrefix = "PPtr<";
            return elementType.StartsWith(referencePrefix, StringComparison.Ordinal)
                ? elementType.Substring(referencePrefix.Length).TrimStart('$').TrimEnd('>')
                : elementType;
        }

        // An auto-property is serialized as "<Speed>k__BackingField"; its name in the code is Speed.
        private static string GetFieldName(SerializedProperty property)
        {
            string name = property.name;
            int end = name.IndexOf(">k__BackingField", StringComparison.Ordinal);
            return end > 0 ? name.Substring(1, end - 1) : name;
        }
    }
}
