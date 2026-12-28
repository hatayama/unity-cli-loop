using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// The tools made of the marked methods, and what the authors of the methods that cannot work are told.
    /// </summary>
    internal sealed class MethodToolCatalog
    {
        // Who has a tool name: the class or method, as it is named in a warning.
        private readonly Dictionary<string, string> _owners = new(StringComparer.Ordinal);
        private readonly List<IUnityCliLoopTool> _tools = new();
        private readonly List<string> _warnings = new();

        private MethodToolCatalog()
        {
        }

        internal IReadOnlyList<IUnityCliLoopTool> Tools => _tools;

        /// <summary>
        /// One text for each method that was left out: which one it is, why, and what to change.
        /// </summary>
        internal IReadOnlyList<string> Warnings => _warnings;

        internal static MethodToolCatalog Create(
            IEnumerable<MethodInfo> methods,
            IReadOnlyList<IUnityCliLoopTool> classTools)
        {
            MethodToolCatalog catalog = new();
            foreach (IUnityCliLoopTool tool in classTools)
            {
                catalog._owners[tool.ToolName] = tool.GetType().FullName;
            }

            // Unity lists the methods in no fixed order, and the first of two with one name keeps it.
            foreach (MethodInfo method in methods.OrderBy(Describe, StringComparer.Ordinal))
            {
                catalog.Add(method);
            }

            return catalog;
        }

        private void Add(MethodInfo method)
        {
            string name = MethodToolName.Of(method);
            List<string> problems = new(MethodToolRules.FindProblems(method));
            string nameProblem = FindNameProblem(name);
            if (nameProblem != null)
            {
                problems.Add($"{nameProblem} Give the method another one with [UnityCliLoopTool(Name = \"...\")].");
            }

            string description = Describe(method);
            if (problems.Count > 0)
            {
                _warnings.Add($"[UnityCliLoop] {description} is not available as a tool. {string.Join(" ", problems)}");
                return;
            }

            _owners.Add(name, description);
            _tools.Add(new MethodTool(name, method));
        }

        private string FindNameProblem(string name)
        {
            if (!MethodToolName.CanBeTyped(name))
            {
                return $"The name '{name}' cannot be typed as a command.";
            }

            if (CliReservedNames.IsCommand(name))
            {
                return $"The name '{name}' belongs to a command of uloop itself.";
            }

            return _owners.TryGetValue(name, out string owner)
                ? $"The name '{name}' already belongs to {owner}."
                : null;
        }

        private static string Describe(MethodInfo method)
        {
            IEnumerable<string> parameters = method.GetParameters()
                .Select(parameter => MethodToolRules.Describe(parameter.ParameterType));
            return $"{method.DeclaringType}.{method.Name}({string.Join(", ", parameters)})".Replace('+', '.');
        }
    }
}
