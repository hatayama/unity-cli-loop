using System.Collections.Generic;
using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Turns the columns the compiler reports into columns of the snippet, whose literals it saw replaced by
    /// parameter names of another length.
    /// </summary>
    internal static class HoistedLiteralColumnMapper
    {
        /// <summary>
        /// Corrects the columns of the errors that lie in the snippet.
        /// </summary>
        internal static void MapToSnippet(
            IReadOnlyList<CompilationError> errors,
            IReadOnlyList<HoistedLiteralBinding> bindings)
        {
            Debug.Assert(errors != null, "errors must not be null");
            Debug.Assert(bindings != null, "bindings must not be null");

            foreach (CompilationError error in errors)
            {
                // The generated code around the snippet has line numbers of its own, which can be the same.
                if (WrapperTemplate.IsUserSnippetFile(error.File))
                {
                    error.Column = MapColumn(error.Line, error.Column, bindings);
                }
            }
        }

        // The bindings are in the order of the snippet, so each one only shifts what comes after it.
        private static int MapColumn(int line, int compiledColumn, IReadOnlyList<HoistedLiteralBinding> bindings)
        {
            int shift = 0;
            foreach (HoistedLiteralBinding binding in bindings)
            {
                int nameColumn = binding.Column + shift;
                if (binding.Line != line || compiledColumn < nameColumn)
                {
                    continue;
                }

                if (compiledColumn < nameColumn + binding.ParameterName.Length)
                {
                    return binding.Column;
                }

                shift += binding.ParameterName.Length - binding.Length;
            }

            return compiledColumn - shift;
        }
    }
}
