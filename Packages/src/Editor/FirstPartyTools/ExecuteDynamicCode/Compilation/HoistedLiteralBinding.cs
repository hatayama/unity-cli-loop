
namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Describes a literal of a snippet that became a parameter, and where it stands in the snippet.
    /// </summary>
    public sealed class HoistedLiteralBinding
    {
        public string ParameterName { get; }
        public string TypeName { get; }
        public object Value { get; }

        /// <summary>The line of the literal in the snippet, counted from 1.</summary>
        public int Line { get; }

        /// <summary>The column of the literal in the snippet, counted from 1.</summary>
        public int Column { get; }

        /// <summary>The number of characters of the literal in the snippet, with quotes or suffix.</summary>
        public int Length { get; }

        public HoistedLiteralBinding(
            string parameterName,
            string typeName,
            object value,
            int line,
            int column,
            int length)
        {
            ParameterName = parameterName;
            TypeName = typeName;
            Value = value;
            Line = line;
            Column = column;
            Length = length;
        }
    }
}
