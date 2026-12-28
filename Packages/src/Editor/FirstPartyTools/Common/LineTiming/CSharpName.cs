using System;
using System.Reflection;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Writes types and methods as C# source names them: nested types with a dot, and generic ones without their arity.
    /// </summary>
    internal static class CSharpName
    {
        internal static string OfType(Type type)
        {
            string ownName = type.Name;
            int arity = ownName.IndexOf('`');
            string name = arity < 0 ? ownName : ownName.Substring(0, arity);
            if (type.IsNested)
            {
                return OfType(type.DeclaringType) + "." + name;
            }

            return string.IsNullOrEmpty(type.Namespace) ? name : type.Namespace + "." + name;
        }

        internal static string OfMethod(MethodInfo method)
        {
            return $"{OfType(method.DeclaringType)}.{OfMethodWithoutType(method)}()";
        }

        /// <summary>
        /// Also leaves out the interface, which the name of an explicitly implemented method starts with.
        /// </summary>
        internal static string OfMethodWithoutType(MethodInfo method)
        {
            return method.Name.Substring(method.Name.LastIndexOf('.') + 1);
        }

        /// <summary>
        /// Whether the compiler made this member up, such as the class behind a lambda. Such names contain a character no
        /// C# name can have.
        /// </summary>
        internal static bool IsCompilerGenerated(MemberInfo member)
        {
            return member.Name.IndexOf('<') >= 0
                || (member.DeclaringType != null && IsCompilerGenerated(member.DeclaringType));
        }
    }
}
