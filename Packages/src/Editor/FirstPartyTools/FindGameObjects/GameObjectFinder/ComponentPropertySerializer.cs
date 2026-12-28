using System;
using System.Collections.Generic;
using System.Linq;

using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Serializes the Inspector-visible fields of a component to ComponentPropertyInfo format
    /// Related classes:
    /// - ComponentSerializer: Uses this to serialize properties
    /// - SerializedFieldReader: Reads the value of each field
    /// </summary>
    public class ComponentPropertySerializer
    {
        public ComponentPropertyInfo[] SerializeProperties(Component component)
        {
            if (component == null)
            {
                return Array.Empty<ComponentPropertyInfo>();
            }

            List<ComponentPropertyInfo> propertyInfos = new();
            // A SerializedObject shows exactly the fields the Inspector shows.
            using SerializedObject serializedObject = new(component);
            Type componentType = component.GetType();
            SerializedFieldReader reader = new(componentType, FindMissingClasses(component));
            SerializedProperty iterator = serializedObject.GetIterator();
            bool hasNext = iterator.NextVisible(true);
            while (hasNext)
            {
                // m_Script is an internal reference, not a user-facing property
                if (iterator.name != "m_Script")
                {
                    propertyInfos.Add(reader.Read(iterator));
                }

                hasNext = iterator.NextVisible(false);
            }

            return propertyInfos.ToArray();
        }

        // Names the classes of managed references whose data is still there but whose class no longer exists.
        private static string[] FindMissingClasses(Component component)
        {
            // Only scripts can have managed references; asking about a built-in component logs an error.
            if (component is not MonoBehaviour || !SerializationUtility.HasManagedReferencesWithMissingTypes(component))
            {
                return Array.Empty<string>();
            }

            return SerializationUtility.GetManagedReferencesWithMissingTypes(component)
                .Select(DescribeMissingClass)
                .Distinct()
                .ToArray();
        }

        private static string DescribeMissingClass(ManagedReferenceMissingType missing)
        {
            // Unity's data writes a nested class with "/"; the answer uses the reflection form for every type.
            string className = missing.className.Replace('/', '+');
            return string.IsNullOrEmpty(missing.namespaceName) ? className : $"{missing.namespaceName}.{className}";
        }
    }
}
