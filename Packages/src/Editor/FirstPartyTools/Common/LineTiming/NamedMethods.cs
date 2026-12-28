using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// The methods of the project a name such as <c>Spawner.Update</c> stands for, or the reason why it stands for none.
    /// </summary>
    internal sealed class NamedMethods
    {
        private const int MaxListedNames = 10;

        private const BindingFlags DeclaredMembers = BindingFlags.DeclaredOnly
            | BindingFlags.Instance
            | BindingFlags.Static
            | BindingFlags.Public
            | BindingFlags.NonPublic;

        /// <summary>The method as C# writes it, for example <c>Game.Spawner.Update()</c>. Null when it was refused.</summary>
        internal string DisplayName { get; }

        /// <summary>All overloads of the method. Empty when it was refused.</summary>
        internal IReadOnlyList<MethodInfo> Overloads { get; }

        /// <summary>Why the name stands for no method, or null.</summary>
        internal string Refusal { get; }

        private NamedMethods(string displayName, IReadOnlyList<MethodInfo> overloads, string refusal)
        {
            DisplayName = displayName;
            Overloads = overloads;
            Refusal = refusal;
        }

        /// <summary>
        /// Finds a method by its type and name. The type may be written with or without its namespace and outer types. A method
        /// the type only inherits is found where it is declared.
        /// </summary>
        /// <param name="scriptTypes">The types the project's scripts declare.</param>
        internal static NamedMethods Find(string name, IReadOnlyCollection<Type> scriptTypes)
        {
            string path = WithoutParentheses((name ?? string.Empty).Trim()).Replace('+', '.');
            int lastDot = path.LastIndexOf('.');
            if (lastDot <= 0 || lastDot == path.Length - 1)
            {
                return Refused($"'{name}' does not name a method. Write it as Type.Method, for example Spawner.Update.");
            }

            string typePath = path.Substring(0, lastDot);
            NamedMethods[] candidates = FindTypes(typePath, scriptTypes)
                .Select(type => FindMethod(type, path.Substring(lastDot + 1), scriptTypes))
                .ToArray();
            if (candidates.Length == 0)
            {
                return Refused($"No script of this project declares a type named '{typePath}'. If a hot reload added it, "
                    + "run `uloop compile` first.");
            }

            NamedMethods[] found = candidates.Where(candidate => candidate.Refusal == null).ToArray();
            if (found.Length > 1)
            {
                return Refused($"'{name}' stands for several methods: {ListNames(found.Select(method => method.DisplayName))}. "
                    + "Write the namespace or the outer type too.");
            }

            return found.Length == 1 ? found[0] : candidates[0];
        }

        private static Type[] FindTypes(string typePath, IReadOnlyCollection<Type> scriptTypes)
        {
            Type[] matches = scriptTypes
                .Where(type => !CSharpName.IsCompilerGenerated(type) && EndsWithPath(CSharpName.OfType(type), typePath))
                .ToArray();
            Type[] exactMatches = matches.Where(type => CSharpName.OfType(type) == typePath).ToArray();
            return exactMatches.Length == 1 ? exactMatches : matches;
        }

        private static bool EndsWithPath(string fullName, string path)
        {
            return fullName == path || fullName.EndsWith("." + path, StringComparison.Ordinal);
        }

        private static NamedMethods FindMethod(Type type, string methodName, IReadOnlyCollection<Type> scriptTypes)
        {
            for (Type declaring = type; declaring != null; declaring = declaring.BaseType)
            {
                MethodInfo[] overloads = declaring.GetMethods(DeclaredMembers)
                    .Where(method => CSharpName.OfMethodWithoutType(method) == methodName)
                    .ToArray();
                if (overloads.Length == 0)
                {
                    continue;
                }

                // The base type of a type is a closed generic, while the scripts declare the open one.
                Type declared = declaring.IsGenericType ? declaring.GetGenericTypeDefinition() : declaring;
                string displayName = CSharpName.OfMethod(overloads[0]);
                return scriptTypes.Contains(declared)
                    ? new NamedMethods(displayName, overloads, null)
                    : Refused($"{displayName} is not in a script of this project. Name the method that calls it.");
            }

            string[] names = type.GetMethods(DeclaredMembers)
                .Where(method => !CSharpName.IsCompilerGenerated(method))
                .Select(CSharpName.OfMethodWithoutType)
                .Distinct()
                .ToArray();
            string known = names.Length == 0 ? "It has none." : $"It has {ListNames(names)}.";
            return Refused($"{CSharpName.OfType(type)} has no method named '{methodName}'. {known} If a hot reload added the method, "
                + "name the method that calls it, or run `uloop compile` first.");
        }

        private static string ListNames(IEnumerable<string> names)
        {
            string[] all = names.ToArray();
            string listed = string.Join(", ", all.Take(MaxListedNames));
            return all.Length > MaxListedNames ? $"{listed} and {all.Length - MaxListedNames} more" : listed;
        }

        private static string WithoutParentheses(string name)
        {
            return name.EndsWith("()", StringComparison.Ordinal) ? name.Substring(0, name.Length - 2) : name;
        }

        private static NamedMethods Refused(string reason)
        {
            return new NamedMethods(null, Array.Empty<MethodInfo>(), reason);
        }
    }
}
