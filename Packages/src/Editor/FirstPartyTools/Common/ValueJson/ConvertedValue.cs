using Newtonsoft.Json.Linq;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// A value as JSON, with what was left out of it.
    /// </summary>
    internal readonly struct ConvertedValue
    {
        internal ConvertedValue(JToken json, string omitted)
        {
            Json = json;
            Omitted = omitted;
        }

        internal JToken Json { get; }

        /// <summary>
        /// What was left out and how to get it, or null when nothing was.
        /// </summary>
        internal string Omitted { get; }
    }
}
