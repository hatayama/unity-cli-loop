using System;
using System.Reflection;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The only properties a --track spec may read. Each entry was reviewed to be an engine getter that
    /// calls no project code; everything else is read through fields, because any other getter (including
    /// engine ones such as uGUI's materialForRendering) can reach project callbacks or change state.
    /// </summary>
    internal static class RecordingTrackPropertyAllowlist
    {
        private static readonly (string TypeFullName, string Property)[] Entries =
        {
            ("UnityEngine.Transform", "position"),
            ("UnityEngine.Transform", "localPosition"),
            ("UnityEngine.Transform", "eulerAngles"),
            ("UnityEngine.Transform", "localEulerAngles"),
            ("UnityEngine.Transform", "localScale"),
            ("UnityEngine.Rigidbody", "velocity"),
            ("UnityEngine.Rigidbody", "linearVelocity"),
            ("UnityEngine.Rigidbody", "angularVelocity"),
            ("UnityEngine.Rigidbody2D", "velocity"),
            ("UnityEngine.Rigidbody2D", "linearVelocity"),
            ("UnityEngine.Rigidbody2D", "angularVelocity"),
            ("UnityEngine.GameObject", "activeSelf"),
            ("UnityEngine.GameObject", "activeInHierarchy"),
            ("UnityEngine.Behaviour", "enabled"),
            ("UnityEngine.CanvasGroup", "alpha")
        };

        internal static string Describe()
        {
            string[] names = new string[Entries.Length];
            for (int i = 0; i < Entries.Length; i++)
            {
                string typeName = Entries[i].TypeFullName.Substring("UnityEngine.".Length);
                names[i] = typeName + "." + Entries[i].Property;
            }

            return string.Join(", ", names);
        }

        internal static bool Contains(PropertyInfo property)
        {
            Type declaringType = property.DeclaringType;
            if (declaringType == null || !IsEngineAssembly(declaringType.Assembly))
            {
                return false;
            }

            foreach ((string typeFullName, string propertyName) in Entries)
            {
                if (string.Equals(declaringType.FullName, typeFullName, StringComparison.Ordinal)
                    && string.Equals(property.Name, propertyName, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        // A project type that happens to be named UnityEngine.Transform must not pass as the engine one.
        private static bool IsEngineAssembly(Assembly assembly)
        {
            string name = assembly.GetName().Name;
            return name == "UnityEngine" || name.StartsWith("UnityEngine.", StringComparison.Ordinal);
        }
    }
}
