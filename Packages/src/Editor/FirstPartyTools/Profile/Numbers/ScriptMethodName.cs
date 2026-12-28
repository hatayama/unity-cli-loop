using System;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Writes a method the way C# source names it, from the forms the Profiler uses.
    /// </summary>
    internal readonly struct ScriptMethodName
    {
        private const string AssemblyEnd = ".dll!";
        private const string NamespaceEnd = "::";
        private const string Constructor = ".ctor";
        private const string StaticConstructor = ".cctor";

        // A hot reload runs added methods, and bodies such as lambdas, from a type of its own. Keep in sync with
        // HotReload/TransformWorker~/ShimNameAllocator and ShimNamespaceNames: tools do not reference each other.
        private static readonly Regex ReloadedType = new Regex(
            @"^(?:UloopHotReloadGlobalShim\.)?(?<source>.+)_UloopHotReloadShims_\d+$", RegexOptions.CultureInvariant);

        private static readonly Regex ReloadedMethodEnd = new Regex(@"__shim\d+$", RegexOptions.CultureInvariant);

        private ScriptMethodName(string assemblyName, string typeName, string methodName)
        {
            Match reloaded = ReloadedType.Match(typeName);
            string sourceType = reloaded.Success ? reloaded.Groups["source"].Value : typeName;
            string sourceMethod = reloaded.Success ? ReloadedMethodEnd.Replace(methodName, string.Empty) : methodName;

            AssemblyName = assemblyName;
            string separator = sourceType.Length > 0 ? "." : string.Empty;
            Display = $"{sourceType}{separator}{sourceMethod}()";
            Target = $"{WithoutTypeArguments(sourceType)}{separator}{sourceMethod}";
        }

        internal string AssemblyName { get; }

        /// <summary>The method as it is shown, for example <c>Game.Pool&lt;T&gt;.Update()</c>.</summary>
        internal string Display { get; }

        /// <summary>The method as <c>--lines</c> takes it, for example <c>Game.Pool.Update</c>.</summary>
        internal string Target { get; }

        internal static bool IsMethodMarker(string markerName)
        {
            return markerName.IndexOf(AssemblyEnd, StringComparison.Ordinal) > 0;
        }

        /// <summary>
        /// Reads the name of a method marker, for example
        /// <c>Assembly-CSharp.dll!Game.Enemies::Spawner.Walk() [Coroutine: MoveNext] [Invoke]</c>.
        /// </summary>
        internal static ScriptMethodName FromMarker(string markerName, IProfiledCode code)
        {
            int assemblyEnd = markerName.IndexOf(AssemblyEnd, StringComparison.Ordinal);
            if (assemblyEnd <= 0)
            {
                throw new ArgumentException($"Not the marker of a method: {markerName}", nameof(markerName));
            }

            string assemblyName = markerName.Substring(0, assemblyEnd);
            string qualified = WithoutArguments(markerName.Substring(assemblyEnd + AssemblyEnd.Length));
            int namespaceEnd = qualified.IndexOf(NamespaceEnd, StringComparison.Ordinal);
            string namespaceName = namespaceEnd > 0 ? qualified.Substring(0, namespaceEnd) : string.Empty;
            string member = namespaceEnd >= 0 ? qualified.Substring(namespaceEnd + NamespaceEnd.Length) : qualified;
            (string typeName, string methodName) = SplitMember(member);

            string knownType = code.FindTypeName(assemblyName, namespaceName, typeName, methodName);
            string sourceMethod = SourceMethod(typeName, methodName);
            if (knownType != null)
            {
                return new ScriptMethodName(assemblyName, knownType, sourceMethod);
            }

            string plainType = IsGenerated(typeName) ? string.Empty : WithoutArity(typeName);
            string prefix = namespaceName.Length > 0 && plainType.Length > 0 ? namespaceName + "." : string.Empty;
            return new ScriptMethodName(assemblyName, prefix + plainType, sourceMethod);
        }

        /// <summary>
        /// Names a loaded method.
        /// </summary>
        internal static ScriptMethodName FromMethod(MethodBase method)
        {
            Type type = method.DeclaringType
                ?? throw new ArgumentException("Only a method of a type has a name in the source.", nameof(method));
            return new ScriptMethodName(
                type.Assembly.GetName().Name, CSharpTypeName.Of(type), SourceMethod(type.Name, method.Name));
        }

        private static string WithoutArguments(string text)
        {
            int argumentsStart = text.IndexOf('(');
            return argumentsStart >= 0 ? text.Substring(0, argumentsStart) : text;
        }

        private static (string typeName, string methodName) SplitMember(string member)
        {
            foreach (string constructor in new[] { Constructor, StaticConstructor })
            {
                if (member.EndsWith("." + constructor, StringComparison.Ordinal))
                {
                    return (member.Substring(0, member.Length - constructor.Length - 1), constructor);
                }
            }

            int methodStart = member.LastIndexOf('.');
            return methodStart < 0
                ? (string.Empty, member)
                : (member.Substring(0, methodStart), member.Substring(methodStart + 1));
        }

        private static bool IsGenerated(string name)
        {
            return name.StartsWith("<", StringComparison.Ordinal);
        }

        // The compiler puts the body of an iterator, an async method, a lambda or a local function into a member of its
        // own and writes the method it came from between angle brackets.
        private static string SourceMethod(string typeName, string methodName)
        {
            string fromMethod = BetweenBrackets(methodName);
            if (fromMethod.Length > 0)
            {
                return fromMethod;
            }

            string fromType = BetweenBrackets(typeName);
            return fromType.Length > 0 ? fromType : methodName;
        }

        private static string BetweenBrackets(string name)
        {
            int end = name.IndexOf('>');
            return IsGenerated(name) && end > 1 ? name.Substring(1, end - 1) : string.Empty;
        }

        // Generic`1<int> becomes Generic<int>, and Generic`1 becomes Generic.
        private static string WithoutArity(string typeName)
        {
            StringBuilder plain = new StringBuilder(typeName.Length);
            for (int index = 0; index < typeName.Length; index++)
            {
                if (typeName[index] != '`')
                {
                    plain.Append(typeName[index]);
                    continue;
                }

                while (index + 1 < typeName.Length && char.IsDigit(typeName[index + 1]))
                {
                    index++;
                }
            }

            return plain.ToString();
        }

        private static string WithoutTypeArguments(string typeName)
        {
            StringBuilder plain = new StringBuilder(typeName.Length);
            int depth = 0;
            foreach (char character in typeName)
            {
                depth += character == '<' ? 1 : 0;
                if (depth == 0)
                {
                    plain.Append(character);
                }

                depth -= character == '>' ? 1 : 0;
            }

            return plain.ToString();
        }
    }
}
