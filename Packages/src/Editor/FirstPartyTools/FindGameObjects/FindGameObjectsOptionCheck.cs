using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

using UnityEditorInternal;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Says why a find-game-objects call cannot be answered with the options it was given.
    /// </summary>
    internal static class FindGameObjectsOptionCheck
    {
        private const int LayerCount = 32;

        /// <summary>
        /// Returns what is wrong with the options, or null when there is nothing to report.
        /// </summary>
        public static string FindError(FindGameObjectsSchema parameters)
        {
            return parameters.SearchMode == SearchMode.selected
                ? FindSelectionError(parameters)
                : FindSearchError(parameters);
        }

        private static string FindSelectionError(FindGameObjectsSchema parameters)
        {
            if (!string.IsNullOrEmpty(parameters.PrefabPath))
            {
                return "--search-mode selected cannot be combined with --prefab-path: the selection is not part of the prefab asset. "
                    + "Search the prefab with another --search-mode.";
            }

            // The whole selection would look like the objects that match them.
            string[] criteria = GetGivenCriteria(parameters);
            return criteria.Length == 0
                ? null
                : $"--search-mode selected reads the whole selection and cannot be combined with {string.Join(", ", criteria)}. "
                    + "Read the selection without search options, or search with another --search-mode.";
        }

        private static string FindSearchError(FindGameObjectsSchema parameters)
        {
            if (GetGivenCriteria(parameters).Length == 0)
            {
                return "At least one search criterion must be provided: --name-pattern, --required-components, --tag, or --layer. "
                    + "To read the current selection, pass --search-mode selected.";
            }

            if (parameters.MaxCount < 1)
            {
                return $"--max-count must be at least 1 (got {parameters.MaxCount}).";
            }

            return FindRegexPatternError(parameters) ?? FindTagError(parameters) ?? FindLayerError(parameters);
        }

        private static string[] GetGivenCriteria(FindGameObjectsSchema parameters)
        {
            List<string> given = new();
            if (!string.IsNullOrEmpty(parameters.NamePattern))
            {
                given.Add("--name-pattern");
            }

            if (parameters.RequiredComponents != null && parameters.RequiredComponents.Any(name => !string.IsNullOrEmpty(name)))
            {
                given.Add("--required-components");
            }

            if (!string.IsNullOrEmpty(parameters.Tag))
            {
                given.Add("--tag");
            }

            if (parameters.Layer.HasValue)
            {
                given.Add("--layer");
            }

            return given.ToArray();
        }

        private static string FindRegexPatternError(FindGameObjectsSchema parameters)
        {
            if (parameters.SearchMode != SearchMode.regex || string.IsNullOrEmpty(parameters.NamePattern))
            {
                return null;
            }

            try
            {
                _ = new Regex(parameters.NamePattern);
                return null;
            }
            catch (ArgumentException ex)
            {
                // .NET offers no check that does not throw, and only the exception carries the parser's reason.
                return $"--name-pattern '{parameters.NamePattern}' is not a valid regular expression: {ex.Message} " +
                       "Fix the pattern, or pass --search-mode contains to search for it as plain text.";
            }
        }

        private static string FindTagError(FindGameObjectsSchema parameters)
        {
            if (string.IsNullOrEmpty(parameters.Tag))
            {
                return null;
            }

            // No object can have an unknown tag, and an empty answer would look like one about a tag no object has.
            string[] tags = InternalEditorUtility.tags;
            return tags.Contains(parameters.Tag)
                ? null
                : $"--tag '{parameters.Tag}' is not a tag of this project. Its tags: {string.Join(", ", tags)}.";
        }

        private static string FindLayerError(FindGameObjectsSchema parameters)
        {
            // A layer without a name is no error: a script can put an object on it.
            if (!parameters.Layer.HasValue || (parameters.Layer.Value >= 0 && parameters.Layer.Value < LayerCount))
            {
                return null;
            }

            IEnumerable<string> namedLayers =
                InternalEditorUtility.layers.Select(layerName => $"{LayerMask.NameToLayer(layerName)} {layerName}");
            return $"--layer {parameters.Layer.Value} is not a layer: Unity has the layers 0 to {LayerCount - 1}. "
                + $"The ones with a name in this project: {string.Join(", ", namedLayers)}.";
        }
    }
}
