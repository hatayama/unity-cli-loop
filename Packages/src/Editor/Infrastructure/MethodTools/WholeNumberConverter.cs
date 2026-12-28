using System;
using System.Globalization;

using Newtonsoft.Json;

namespace io.github.hatayama.UnityCliLoop.Infrastructure
{
    /// <summary>
    /// Reads whole numbers, also those that a list typed with commas holds as text. Refuses a fraction, which the JSON
    /// reader would round without a word.
    /// </summary>
    internal sealed class WholeNumberConverter : JsonConverter
    {
        public override bool CanConvert(Type objectType)
        {
            Type numberType = Nullable.GetUnderlyingType(objectType) ?? objectType;
            return numberType == typeof(int) || numberType == typeof(long);
        }

        public override object ReadJson(
            JsonReader reader,
            Type objectType,
            object existingValue,
            JsonSerializer serializer)
        {
            Type numberType = Nullable.GetUnderlyingType(objectType);
            if (reader.TokenType == JsonToken.Null && numberType != null)
            {
                return null;
            }

            string text = Convert.ToString(reader.Value ?? reader.TokenType, CultureInfo.InvariantCulture);
            bool isWholeNumber =
                decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal number)
                && number == decimal.Truncate(number);
            if (!isWholeNumber)
            {
                throw new JsonSerializationException($"'{text}' is not a whole number.");
            }

            try
            {
                return Convert.ChangeType(number, numberType ?? objectType, CultureInfo.InvariantCulture);
            }
            catch (OverflowException exception)
            {
                throw new JsonSerializationException($"{text} is out of range.", exception);
            }
        }

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            throw new NotSupportedException();
        }
    }
}
