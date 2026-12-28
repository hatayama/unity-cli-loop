namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// A returned value in the form the caller gets it.
    /// </summary>
    internal readonly struct SnippetResultValue
    {
        internal SnippetResultValue(object value, string omitted)
        {
            Value = value;
            Omitted = omitted;
        }

        /// <summary>
        /// A JObject or JArray for a structured value, otherwise the value's text.
        /// </summary>
        internal object Value { get; }

        /// <summary>
        /// What was left out and how to get it, or null when nothing was.
        /// </summary>
        internal string Omitted { get; }
    }
}
