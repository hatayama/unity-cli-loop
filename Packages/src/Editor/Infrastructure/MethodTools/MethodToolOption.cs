using System;
using System.ComponentModel;
using System.Reflection;
using System.Text;

using io.github.hatayama.UnityCliLoop.ToolContracts;
using ReflectedParameter = System.Reflection.ParameterInfo;
using ToolParameterInfo = io.github.hatayama.UnityCliLoop.ToolContracts.ParameterInfo;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// A parameter of a tool method as an option of the CLI: how it is offered, and what the method gets without it.
    /// </summary>
    internal sealed class MethodToolOption
    {
        private readonly ReflectedParameter _parameter;

        internal MethodToolOption(ReflectedParameter parameter)
        {
            _parameter = parameter;
            Type valueType = Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType;
            bool isParamsList = parameter.IsDefined(typeof(ParamArrayAttribute), false);
            // The CLI can only switch a flag on, so a flag that had to be given could never be off.
            IsRequired = !parameter.HasDefaultValue && !isParamsList && valueType != typeof(bool);
            ArgumentWhenOmitted = isParamsList
                ? Array.CreateInstance(parameter.ParameterType.GetElementType(), 0)
                : ReadDefault(parameter, valueType);
            Schema = new ToolParameterInfo(
                UnityCliLoopToolParameterSchemaGenerator.FindParameterType(parameter.ParameterType),
                parameter.GetCustomAttribute<DescriptionAttribute>()?.Description,
                DescribeDefault(ArgumentWhenOmitted),
                UnityCliLoopToolParameterSchemaGenerator.GetEnumValues(parameter.ParameterType));
        }

        /// <summary>
        /// The key that the CLI sends the value under.
        /// </summary>
        internal string PropertyName => _parameter.Name;

        /// <summary>
        /// The option as it is typed, such as --max-count.
        /// </summary>
        internal string OptionName => NameOf(_parameter);

        internal Type ArgumentType => _parameter.ParameterType;

        internal bool IsRequired { get; }

        internal object ArgumentWhenOmitted { get; }

        internal ToolParameterInfo Schema { get; }

        /// <summary>
        /// Spells the option as the CLI does (OptionNameForProperty in cli/common/tooldocs): a dash before every
        /// capital letter, and --no-x for a flag that is on by default.
        /// </summary>
        internal static string NameOf(ReflectedParameter parameter)
        {
            StringBuilder name = new("--");
            if (parameter.HasDefaultValue && parameter.DefaultValue is true)
            {
                name.Append("no-");
            }

            for (int i = 0; i < parameter.Name.Length; i++)
            {
                char character = parameter.Name[i];
                if (i > 0 && character >= 'A' && character <= 'Z')
                {
                    name.Append('-');
                }

                name.Append(char.ToLowerInvariant(character));
            }

            return name.ToString();
        }

        private static object ReadDefault(ReflectedParameter parameter, Type valueType)
        {
            if (!parameter.HasDefaultValue)
            {
                return parameter.ParameterType == typeof(bool) ? false : null;
            }

            object value = parameter.DefaultValue;
            // The runtime may give an enum's default as its number.
            return value != null && valueType.IsEnum ? Enum.ToObject(valueType, value) : value;
        }

        // By name, because the CLI would take a number for the position in the list of names.
        private static object DescribeDefault(object value)
        {
            return value switch
            {
                Enum name => name.ToString(),
                Array => null,
                _ => value
            };
        }
    }
}
