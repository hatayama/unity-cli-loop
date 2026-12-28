using System.Collections.Generic;
using Debug = UnityEngine.Debug;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Collects the using directives of a snippet together with the #if groups they stand in, so that a
    /// directive keeps its condition when it moves to the top of the generated file.
    /// </summary>
    internal sealed class SnippetUsingDirectiveCollector
    {
        private readonly List<string> _directives = new();
        private readonly List<string> _directivesWithConditions = new();
        private int _conditionDepth;
        private bool _hasConditionalDirective;

        /// <summary>
        /// The lines for the top of the file, without conditions when no using directive depends on one.
        /// </summary>
        public IReadOnlyList<string> Lines => _hasConditionalDirective ? _directivesWithConditions : _directives;

        public void AddUsing(string directive)
        {
            Debug.Assert(!string.IsNullOrEmpty(directive), "directive must not be empty");

            _directives.Add(directive);
            _directivesWithConditions.Add(directive);
            _hasConditionalDirective |= _conditionDepth > 0;
        }

        /// <summary>
        /// Records an #if, #elif, #else or #endif. Every one of the snippet has to be passed, in its order.
        /// </summary>
        public void AddCondition(string source, int position, int length)
        {
            if (SourceTokenScanner.IsDirectiveNamed(source, position, "if"))
            {
                _conditionDepth++;
            }
            else if (SourceTokenScanner.IsDirectiveNamed(source, position, "endif"))
            {
                _conditionDepth--;
            }

            _directivesWithConditions.Add(source.Substring(position, length).TrimEnd());
        }
    }
}
