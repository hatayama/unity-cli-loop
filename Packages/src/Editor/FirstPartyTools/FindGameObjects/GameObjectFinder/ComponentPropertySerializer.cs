using System;
using System.Collections.Generic;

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
            SerializedFieldReader reader = new(componentType);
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
    }
}
