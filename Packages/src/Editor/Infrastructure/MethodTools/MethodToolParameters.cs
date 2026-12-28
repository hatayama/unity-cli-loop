using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using io.github.hatayama.UnityCliLoop.ToolContracts;
using ReflectedParameter = System.Reflection.ParameterInfo;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// The parameter list of a tool method: the options it offers, and the arguments it gets from a call.
    /// </summary>
    internal sealed class MethodToolParameters
    {
        private static readonly JsonSerializer ArgumentSerializer = JsonSerializer.Create(new JsonSerializerSettings
        {
            Converters = { new CaseInsensitiveStringEnumConverter(), new WholeNumberConverter() }
        });

        private readonly string _toolName;

        // One entry per parameter, null for a parameter that takes the token of the call.
        private readonly MethodToolOption[] _options;

        internal MethodToolParameters(string toolName, MethodInfo method)
        {
            _toolName = toolName;
            _options = method.GetParameters()
                .Select(parameter => IsCancellationToken(parameter) ? null : new MethodToolOption(parameter))
                .ToArray();
            Schema = new ToolParameterSchema(
                Options.ToDictionary(option => option.PropertyName, option => option.Schema),
                Options.Where(option => option.IsRequired).Select(option => option.PropertyName).ToArray());
        }

        internal ToolParameterSchema Schema { get; }

        private IEnumerable<MethodToolOption> Options => _options.Where(option => option != null);

        internal static bool IsCancellationToken(ReflectedParameter parameter)
        {
            return parameter.ParameterType == typeof(CancellationToken);
        }

        /// <summary>
        /// Gives the arguments for a call. Throws a validation exception that names the option when one is missing or
        /// its value does not fit the parameter.
        /// </summary>
        internal object[] ReadArguments(JToken call, CancellationToken ct)
        {
            JObject values = ReadValues(call);
            string[] missing = Options
                .Where(option => option.IsRequired && values[option.PropertyName] == null)
                .Select(option => option.OptionName)
                .ToArray();
            if (missing.Length > 0)
            {
                throw new UnityCliLoopToolParameterValidationException(
                    $"Tool '{_toolName}' cannot run without {string.Join(" and ", missing)}.");
            }

            return _options.Select(option => option == null ? ct : ReadArgument(option, values)).ToArray();
        }

        private JObject ReadValues(JToken call)
        {
            if (call == null || call.Type == JTokenType.Null)
            {
                return new JObject();
            }

            return call as JObject ?? throw new UnityCliLoopToolParameterValidationException(
                $"The parameters of tool '{_toolName}' must be a JSON object, not {call.Type}.");
        }

        private object ReadArgument(MethodToolOption option, JObject values)
        {
            JToken value = values[option.PropertyName];
            if (value == null)
            {
                return option.ArgumentWhenOmitted;
            }

            try
            {
                return value.ToObject(option.ArgumentType, ArgumentSerializer);
            }
            catch (JsonException exception)
            {
                throw new UnityCliLoopToolParameterValidationException(
                    $"Parameter type mismatch for tool '{_toolName}': {option.OptionName}: {exception.Message}",
                    exception);
            }
        }
    }
}
