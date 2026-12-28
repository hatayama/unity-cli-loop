using System;
using System.Collections.Generic;
using System.Reflection;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Finds the C# type behind a serialized field. Unity's own serialized data does not say which enum a number
    /// belongs to. Every lookup returns null when there is no such type, as for the native fields of built-in components.
    /// </summary>
    internal static class SerializedFieldTypes
    {
        internal static Type FindField(Type owner, string fieldName)
        {
            const BindingFlags flags =
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            // Reflection does not hand out private fields of a base type, so every level is asked.
            for (Type type = owner; type != null; type = type.BaseType)
            {
                FieldInfo field = type.GetField(fieldName, flags);
                if (field != null)
                {
                    return field.FieldType;
                }
            }

            return null;
        }

        internal static Type FindElement(Type collection)
        {
            if (collection == null)
            {
                return null;
            }

            if (collection.IsArray)
            {
                return collection.GetElementType();
            }

            bool isList = collection.IsGenericType && collection.GetGenericTypeDefinition() == typeof(List<>);
            return isList ? collection.GetGenericArguments()[0] : null;
        }
    }
}
