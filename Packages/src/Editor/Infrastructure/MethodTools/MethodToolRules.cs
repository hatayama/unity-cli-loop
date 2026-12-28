using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

using io.github.hatayama.UnityCliLoop.ToolContracts;
using ReflectedParameter = System.Reflection.ParameterInfo;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// Says why a method cannot be a tool, each reason with the change that makes it one.
    /// </summary>
    internal static class MethodToolRules
    {
        internal static IReadOnlyList<string> FindProblems(MethodInfo method)
        {
            List<string> problems = new();
            if (!method.IsStatic)
            {
                problems.Add("It is not static. Declare it static, or write a tool class.");
            }

            if (method.ContainsGenericParameters)
            {
                problems.Add("The method or its type is generic. Write one method per type.");
            }

            string returnProblem = FindReturnProblem(method);
            if (returnProblem != null)
            {
                problems.Add(returnProblem);
            }

            ReflectedParameter[] parameters = method.GetParameters();
            problems.AddRange(parameters.Select(FindParameterProblem).Where(problem => problem != null));
            problems.AddRange(FindSharedOptions(parameters));
            return problems;
        }

        /// <summary>
        /// Names a type without its namespace, such as List&lt;GameObject&gt; or ref Int32.
        /// </summary>
        internal static string Describe(Type type)
        {
            if (type.IsByRef)
            {
                return $"ref {Describe(type.GetElementType())}";
            }

            int genericMark = type.Name.IndexOf('`');
            if (genericMark < 0 || type.IsArray)
            {
                return type.Name;
            }

            string arguments = string.Join(", ", type.GetGenericArguments().Select(Describe));
            return $"{type.Name.Substring(0, genericMark)}<{arguments}>";
        }

        private static string FindReturnProblem(MethodInfo method)
        {
            Type type = method.ReturnType;
            if (type.IsByRef)
            {
                return "It returns by reference. Return the value itself.";
            }

            if (type.IsByRefLike || type.IsPointer)
            {
                return $"It returns {Describe(type)}, which cannot be handed on. Return an array.";
            }

            if (typeof(IEnumerator).IsAssignableFrom(type))
            {
                return $"It returns {Describe(type)}, which uloop does not run as a coroutine. Return a Task.";
            }

            if (type == typeof(void) && method.IsDefined(typeof(AsyncStateMachineAttribute), false))
            {
                return "It is async void, so its end and its exceptions would be missed. Declare it async Task.";
            }

            bool isOtherAwaitable = !typeof(Task).IsAssignableFrom(type)
                && type.GetMethod(nameof(Task.GetAwaiter), Type.EmptyTypes) != null;
            return isOtherAwaitable
                ? $"It returns {Describe(type)}, which uloop does not wait for. Return Task or Task<T>."
                : null;
        }

        private static string FindParameterProblem(ReflectedParameter parameter)
        {
            if (parameter.ParameterType.IsByRef)
            {
                return $"Parameter '{parameter.Name}' is passed by reference. Remove ref, out or in.";
            }

            if (MethodToolParameters.IsCancellationToken(parameter))
            {
                return null;
            }

            if (!CanBeOption(parameter.ParameterType))
            {
                return $"Parameter '{parameter.Name}' has the type {Describe(parameter.ParameterType)}, which an option "
                    + "cannot hold. Use string, bool, int, long, float, double, decimal, an enum, or an array, List or "
                    + "Dictionary of them.";
            }

            string option = MethodToolOption.NameOf(parameter);
            return CliReservedNames.IsOption(option)
                ? $"Parameter '{parameter.Name}' becomes {option}, which uloop itself uses. Rename it."
                : null;
        }

        private static IEnumerable<string> FindSharedOptions(IEnumerable<ReflectedParameter> parameters)
        {
            return parameters
                .Where(parameter => !MethodToolParameters.IsCancellationToken(parameter))
                .GroupBy(MethodToolOption.NameOf)
                .Where(group => group.Count() > 1)
                .Select(group =>
                    $"Parameters {string.Join(" and ", group.Select(parameter => $"'{parameter.Name}'"))} "
                    + $"all become {group.Key}. Rename one.");
        }

        private static bool CanBeOption(Type type)
        {
            if (type.IsArray)
            {
                return type.GetArrayRank() == 1 && CanBeOption(type.GetElementType());
            }

            Type collection = type.IsGenericType ? type.GetGenericTypeDefinition() : null;
            Type[] parts = type.GetGenericArguments();
            if (collection == typeof(List<>))
            {
                return CanBeOption(parts[0]);
            }

            // The keys of a JSON object are texts, which only single values can be read from.
            return collection == typeof(Dictionary<,>)
                ? IsSingleValue(parts[0]) && CanBeOption(parts[1])
                : IsSingleValue(type);
        }

        private static bool IsSingleValue(Type type)
        {
            return UnityCliLoopToolParameterSchemaGenerator.FindParameterType(type) is "string" or "boolean" or "number";
        }
    }
}
