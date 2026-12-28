using Newtonsoft.Json.Linq;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Turns the value a snippet returned into JSON when it is structured, and into its text otherwise. Must run on
    /// the main thread, because the conversion reads Unity objects.
    /// </summary>
    internal static class SnippetResultConverter
    {
        internal static SnippetResultValue Convert(object value)
        {
            if (value == null)
            {
                return new SnippetResultValue(string.Empty, null);
            }

            ConvertedValue converted = ValueJsonConverter.Convert(value);
            if (converted.Json is JContainer)
            {
                return new SnippetResultValue(converted.Json, converted.Omitted);
            }

            // Scripts compare single values, so they keep the text ToString gives, not the JSON spelling.
            string text = converted.Json.Type == JTokenType.String ? (string)converted.Json : ValueText.Read(value);
            return new SnippetResultValue(text, null);
        }
    }
}
