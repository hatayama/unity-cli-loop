using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Reads --track as an array of strings only. Json.NET would otherwise turn 1, true or null into "1",
    /// "True" or a null entry, and a spec that was never written as text must not be guessed into one.
    /// </summary>
    internal sealed class RecordingTrackStringArrayConverter : JsonConverter
    {
        public override bool CanConvert(Type objectType)
        {
            return objectType == typeof(string[]);
        }

        public override bool CanWrite => false;

        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
        {
            JToken token = JToken.Load(reader);
            if (token.Type == JTokenType.Null)
            {
                return new string[0];
            }

            if (token.Type != JTokenType.Array)
            {
                throw new JsonSerializationException("--track must be an array of strings.");
            }

            List<string> items = new List<string>();
            foreach (JToken item in (JArray)token)
            {
                if (item.Type != JTokenType.String)
                {
                    throw new JsonSerializationException(
                        $"--track entries must be strings; got {item.Type.ToString().ToLowerInvariant()} '{item}'.");
                }

                items.Add((string)item);
            }

            return items.ToArray();
        }

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            throw new NotSupportedException("--track is only read.");
        }
    }
}
