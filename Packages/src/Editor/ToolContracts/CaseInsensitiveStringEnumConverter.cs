using System;
using System.Linq;
using Newtonsoft.Json;

namespace io.github.hatayama.UnityCliLoop.ToolContracts
{
    /// <summary>
    /// Parses tool enum parameters from JSON string tokens and lists valid enum names on failure.
    /// Case-insensitive string matching already worked with the default Newtonsoft enum reader;
    /// this converter exists so invalid values return an explicit Valid values list.
    /// Integer tokens are rejected because the CLI only sends string enum values.
    /// </summary>
    internal sealed class CaseInsensitiveStringEnumConverter : JsonConverter
    {
        public override bool CanConvert(Type objectType)
        {
            Type enumType = Nullable.GetUnderlyingType(objectType) ?? objectType;
            return enumType.IsEnum;
        }

        public override object ReadJson(
            JsonReader reader,
            Type objectType,
            object existingValue,
            JsonSerializer serializer)
        {
            if (reader.TokenType == JsonToken.Null)
            {
                Type underlyingType = Nullable.GetUnderlyingType(objectType);
                if (underlyingType != null)
                {
                    return null;
                }

                throw new JsonSerializationException(
                    $"Cannot convert null value to {objectType.Name}.");
            }

            Type enumType = Nullable.GetUnderlyingType(objectType) ?? objectType;

            if (reader.TokenType != JsonToken.String)
            {
                throw new JsonSerializationException(
                    $"Enum parameter values must be JSON strings. Received {reader.TokenType} token " +
                    $"'{reader.Value}' for type '{enumType.Name}'.");
            }

            string rawValue = reader.Value?.ToString() ?? string.Empty;
            string[] validValues = Enum.GetNames(enumType);
            // Not Enum.TryParse, which also takes any number, and several names as one combined value.
            string name = validValues.FirstOrDefault(
                candidate => string.Equals(candidate, rawValue.Trim(), StringComparison.OrdinalIgnoreCase));
            if (name != null)
            {
                return Enum.Parse(enumType, name);
            }

            string pathSuffix = string.IsNullOrEmpty(reader.Path) ? string.Empty : $" Path '{reader.Path}'.";
            throw new JsonSerializationException(
                $"Error converting value \"{rawValue}\" to type '{enumType.Name}'.{pathSuffix} " +
                $"Valid values: {string.Join(", ", validValues)}.");
        }

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            if (value == null)
            {
                writer.WriteNull();
                return;
            }

            writer.WriteValue(value.ToString());
        }
    }
}
