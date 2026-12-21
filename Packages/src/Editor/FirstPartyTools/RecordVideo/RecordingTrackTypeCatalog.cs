using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The component types and assemblies a --track type name may refer to. Only already-loaded
    /// assemblies are consulted, so a spec can never make the Editor load an assembly.
    /// </summary>
    internal sealed class RecordingTrackTypeCatalog
    {
        private readonly IReadOnlyList<Type> _componentTypes;
        private readonly IReadOnlyList<Assembly> _assemblies;

        internal RecordingTrackTypeCatalog(IReadOnlyList<Type> componentTypes, IReadOnlyList<Assembly> assemblies)
        {
            _componentTypes = componentTypes ?? throw new ArgumentNullException(nameof(componentTypes));
            _assemblies = assemblies ?? throw new ArgumentNullException(nameof(assemblies));
        }

        internal static RecordingTrackTypeCatalog FromEditor()
        {
            List<Type> types = new List<Type>(TypeCache.GetTypesDerivedFrom<Component>());
            types.Add(typeof(Component));
            return new RecordingTrackTypeCatalog(types, AppDomain.CurrentDomain.GetAssemblies());
        }

        internal List<Type> FindComponentsBySimpleName(string simpleName)
        {
            List<Type> matches = new List<Type>();
            foreach (Type type in _componentTypes)
            {
                if (type.ContainsGenericParameters)
                {
                    continue;
                }

                if (string.Equals(type.Name, simpleName, StringComparison.Ordinal))
                {
                    matches.Add(type);
                }
            }

            return matches;
        }

        /// <summary>
        /// Returns null when no loaded assembly has that simple name.
        /// </summary>
        internal Assembly FindLoadedAssembly(string assemblyName)
        {
            foreach (Assembly assembly in _assemblies)
            {
                if (string.Equals(assembly.GetName().Name, assemblyName, StringComparison.Ordinal))
                {
                    return assembly;
                }
            }

            return null;
        }
    }
}
