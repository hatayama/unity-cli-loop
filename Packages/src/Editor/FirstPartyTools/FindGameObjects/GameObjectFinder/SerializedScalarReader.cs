using System;
using System.Globalization;

using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads serialized fields that hold one value of a fixed size: numbers, texts, enums, references and Unity's
    /// value types.
    /// </summary>
    internal static class SerializedScalarReader
    {
        /// <summary>
        /// Returns the field's value, or null when the field is of another kind.
        /// </summary>
        /// <param name="property">The field to read.</param>
        /// <param name="fieldType">The C# type of the field, or null when it is unknown.</param>
        internal static JToken TryRead(SerializedProperty property, Type fieldType)
        {
            return TryReadNumber(property) ?? TryReadText(property, fieldType) ?? TryReadUnityValue(property);
        }

        private static JToken TryReadNumber(SerializedProperty property)
        {
            switch (property.propertyType)
            {
                case SerializedPropertyType.Integer:
                    return property.numericType == SerializedPropertyNumericType.UInt64
                        ? new JValue(property.ulongValue)
                        : new JValue(property.longValue);
                case SerializedPropertyType.Float:
                    return property.numericType == SerializedPropertyNumericType.Double
                        ? new JValue(property.doubleValue)
                        : new JValue(property.floatValue);
                case SerializedPropertyType.Boolean:
                    return new JValue(property.boolValue);
                case SerializedPropertyType.LayerMask:
                    return new JValue(property.intValue);
#if UNITY_6000_0_OR_NEWER
                case SerializedPropertyType.RenderingLayerMask:
                    return new JValue(property.uintValue);
#endif
                default:
                    return null;
            }
        }

        private static JToken TryReadText(SerializedProperty property, Type fieldType)
        {
            switch (property.propertyType)
            {
                case SerializedPropertyType.String:
                    return new JValue(property.stringValue);
                case SerializedPropertyType.Character:
                    return new JValue(((char)property.intValue).ToString());
                case SerializedPropertyType.Enum:
                    return new JValue(ReadEnum(property, fieldType));
                case SerializedPropertyType.Hash128:
                    return new JValue(property.hash128Value.ToString());
#if UNITY_6000_3_OR_NEWER
                case SerializedPropertyType.EntityId:
                    return new JValue(property.entityIdValue.ToString());
#endif
#if UNITY_6000_4_OR_NEWER
                case SerializedPropertyType.GUID:
                    return new JValue(property.guidValue.ToString());
#endif
                case SerializedPropertyType.ObjectReference:
                    return ReadObjectReference(property);
                case SerializedPropertyType.ExposedReference:
                    // A component has no table that replaces the default, so the default is the value. Its own
                    // property also tells a deleted object from an unset one.
                    return ReadObjectReference(property.FindPropertyRelative("defaultValue"));
                default:
                    return null;
            }
        }

        private static JToken TryReadUnityValue(SerializedProperty property)
        {
            object value = property.propertyType switch
            {
                SerializedPropertyType.Color => property.colorValue,
                SerializedPropertyType.Vector2 => property.vector2Value,
                SerializedPropertyType.Vector3 => property.vector3Value,
                SerializedPropertyType.Vector4 => property.vector4Value,
                SerializedPropertyType.Vector2Int => property.vector2IntValue,
                SerializedPropertyType.Vector3Int => property.vector3IntValue,
                SerializedPropertyType.Quaternion => property.quaternionValue,
                SerializedPropertyType.Rect => property.rectValue,
                SerializedPropertyType.RectInt => property.rectIntValue,
                SerializedPropertyType.Bounds => property.boundsValue,
                SerializedPropertyType.BoundsInt => property.boundsIntValue,
                _ => null
            };
            return value == null ? null : UnityValueJson.TryConvert(value);
        }

        private static string ReadEnum(SerializedProperty property, Type fieldType)
        {
            if (fieldType != null && fieldType.IsEnum)
            {
                // Gives the names of combined flags, and the number when a value has no name.
                return Enum.ToObject(fieldType, property.longValue).ToString();
            }

            int index = property.enumValueIndex;
            string[] names = property.enumNames;
            return index >= 0 && index < names.Length
                ? names[index]
                : property.intValue.ToString(CultureInfo.InvariantCulture);
        }

        private static JObject ReadObjectReference(SerializedProperty property)
        {
            UnityEngine.Object referenced = property.objectReferenceValue;
            if (referenced != null)
            {
                return CreateReference(referenced.name, referenced.GetType().Name, GetObjectId(referenced));
            }

            return HasStoredObjectReferenceId(property)
                ? CreateReference("Missing", "Missing", GetStoredObjectReferenceId(property))
                : CreateReference("None", "None", "0");
        }

        private static JObject CreateReference(string name, string type, string entityId)
        {
            return new JObject { ["name"] = name, ["type"] = type, ["entityId"] = entityId };
        }

        private static bool HasStoredObjectReferenceId(SerializedProperty property)
        {
#if UNITY_6000_4_OR_NEWER
            return property.objectReferenceEntityIdValue != EntityId.None;
#else
            return property.objectReferenceInstanceIDValue != 0;
#endif
        }

        private static string GetStoredObjectReferenceId(SerializedProperty property)
        {
#if UNITY_6000_4_OR_NEWER
            return property.objectReferenceEntityIdValue.ToString();
#else
            int instanceId = property.objectReferenceInstanceIDValue;
            return instanceId.ToString(CultureInfo.InvariantCulture);
#endif
        }

        private static string GetObjectId(UnityEngine.Object referenced)
        {
#if UNITY_6000_4_OR_NEWER
            return referenced.GetEntityId().ToString();
#else
            int instanceId = referenced.GetInstanceID();
            return instanceId.ToString(CultureInfo.InvariantCulture);
#endif
        }
    }
}
