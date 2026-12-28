using System.Collections.Generic;
using System.Linq;
using System.Text;
using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Builds the namespace/class/method wrapper for top-level user code and puts the types it declares beside
    /// the class.
    /// Method signatures are compatible with CommandRunner's FindExecuteAsyncMethod.
    /// </summary>
    internal static class WrapperTemplate
    {
        internal const string UserSnippetFileName = "user-snippet.cs";
        internal const string UserCodeStartMarker = "#line 1 \"" + UserSnippetFileName + "\"";
        internal const string UserCodeEndMarker = "#line default";
        internal const string ExecuteMethodName = "ExecuteAsync";
        internal const int UserBodyIndentSpaces = 12;

        private static readonly DefaultUsingAlias[] DefaultUsingAliases =
        {
            new("Object", "UnityEngine.Object"),
            new("Random", "UnityEngine.Random"),
        };

        public static string Build(
            IReadOnlyList<string> usingDirectives,
            IReadOnlyCollection<string> aliasedNames,
            string namespaceName,
            string className,
            string body,
            IReadOnlyList<string> preambleLines = null,
            string declaredTypes = null)
        {
            Debug.Assert(usingDirectives != null, "usingDirectives must not be null");
            Debug.Assert(aliasedNames != null, "aliasedNames must not be null");

            StringBuilder sb = new();

            sb.AppendLine("#pragma warning disable CS0162");
            sb.AppendLine("#pragma warning disable CS1998");
            sb.AppendLine("using System;");
            sb.AppendLine("using System.Linq;");
            sb.AppendLine("using System.Collections.Generic;");
            sb.AppendLine("using System.Threading;");
            sb.AppendLine("using System.Threading.Tasks;");
            sb.AppendLine("using UnityEngine;");
            sb.AppendLine("using UnityEditor;");
            AppendDefaultUsingAliases(sb, aliasedNames);

            foreach (string directive in usingDirectives)
            {
                sb.AppendLine(directive);
            }

            sb.AppendLine();
            if (declaredTypes != null)
            {
                // Mono inlines small methods, and the stack trace of an exception then names the line of the
                // call instead of the line in the declared type that failed. Mono only reads this
                // constructor, with the disabled optimizer as its second argument.
                sb.AppendLine("[assembly: System.Diagnostics.Debuggable(false, true)]");
            }

            sb.AppendLine($"namespace {namespaceName}");
            sb.AppendLine("{");
            sb.AppendLine($"    public class {className}");
            sb.AppendLine("    {");
            sb.AppendLine($"        public async System.Threading.Tasks.Task<object> {ExecuteMethodName}(");
            sb.AppendLine("            System.Collections.Generic.Dictionary<string, object> parameters = null,");
            sb.AppendLine("            System.Threading.CancellationToken ct = default)");
            sb.AppendLine("        {");

            if (preambleLines != null)
            {
                foreach (string preambleLine in preambleLines)
                {
                    sb.AppendLine($"            {preambleLine}");
                }
            }

            AppendUserCode(sb, body);
            sb.AppendLine("        }");
            // Why no sync Execute(): the runtime always prefers ExecuteAsync and passes the real
            // combined CancellationToken. A sync wrapper that called ExecuteAsync(..., default)
            // discarded that token and added an unused sync-over-async landmine.
            sb.AppendLine("    }");
            if (declaredTypes != null)
            {
                // Beside the class, not inside it: a class with extension methods cannot be nested.
                AppendUserCode(sb, declaredTypes);
            }

            sb.AppendLine("}");
            if (declaredTypes != null)
            {
                // The compiler needs this type for the init accessors that a positional record has, and
                // the class library of Unity does not contain it.
                sb.AppendLine("namespace System.Runtime.CompilerServices { internal static class IsExternalInit { } }");
            }

            return sb.ToString();
        }

        private static void AppendUserCode(StringBuilder sb, string code)
        {
            sb.AppendLine(UserCodeStartMarker);

            foreach (string line in code.Split('\n'))
            {
                sb.AppendLine($"{new string(' ', UserBodyIndentSpaces)}{line.TrimEnd('\r')}");
            }

            sb.AppendLine(UserCodeEndMarker);
            sb.AppendLine("#line hidden");
        }

        private static void AppendDefaultUsingAliases(
            StringBuilder sb,
            IReadOnlyCollection<string> aliasedNames)
        {
            for (int index = 0; index < DefaultUsingAliases.Length; index++)
            {
                DefaultUsingAlias alias = DefaultUsingAliases[index];
                if (aliasedNames.Contains(alias.Name))
                {
                    continue;
                }

                sb.AppendLine($"using {alias.Name} = {alias.TargetTypeName};");
            }
        }

        private readonly struct DefaultUsingAlias
        {
            public string Name { get; }

            public string TargetTypeName { get; }

            public DefaultUsingAlias(string name, string targetTypeName)
            {
                Name = name;
                TargetTypeName = targetTypeName;
            }
        }
    }
}
