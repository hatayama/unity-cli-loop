using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Words the difference between the packages Unity had loaded and the ones it has loaded now.
    /// </summary>
    internal static class LoadedPackageChangeDescriber
    {
        // The CLI finds this sentence in a compile's Message by its prefix and repeats it in the run-tests
        // answer, so it must stay the last part of Message and equal loadedPackagesSentencePrefix in Go.
        internal const string SentencePrefix = "Packages loaded before this compile: ";

        /// <summary>
        /// Returns one sentence that names every package added, removed or changed, or says that none was.
        /// </summary>
        internal static string Describe(
            IReadOnlyDictionary<string, LoadedPackage> before,
            IReadOnlyDictionary<string, LoadedPackage> after)
        {
            Debug.Assert(before != null, "before must not be null");
            Debug.Assert(after != null, "after must not be null");

            List<string> added = after
                .Where(package => !before.ContainsKey(package.Key))
                .Select(package => $"{package.Key} {package.Value.Version}")
                .ToList();
            List<string> removed = before
                .Where(package => !after.ContainsKey(package.Key))
                .Select(package => $"{package.Key} {package.Value.Version}")
                .ToList();
            List<string> changed = after
                .Where(package => before.ContainsKey(package.Key) && IsChanged(before[package.Key], package.Value))
                .Select(package => DescribeChange(package.Key, before[package.Key], package.Value))
                .ToList();

            List<string> groups = new();
            AddGroup(groups, "added", added);
            AddGroup(groups, "removed", removed);
            AddGroup(groups, "changed", changed);
            return SentencePrefix + (groups.Count == 0 ? "no package changed" : string.Join("; ", groups)) + ".";
        }

        /// <summary>
        /// Whether a note about packages reports a load, as opposed to one that was left undone.
        /// </summary>
        internal static bool ReportsLoad(string packagesNote)
        {
            return packagesNote != null && packagesNote.StartsWith(SentencePrefix, StringComparison.Ordinal);
        }

        private static bool IsChanged(LoadedPackage before, LoadedPackage after)
        {
            return before.Version != after.Version || before.Source != after.Source;
        }

        private static string DescribeChange(string name, LoadedPackage before, LoadedPackage after)
        {
            return before.Version == after.Version
                ? $"{name} {after.Version} (same version from another source)"
                : $"{name} {before.Version} -> {after.Version}";
        }

        private static void AddGroup(List<string> groups, string verb, List<string> packages)
        {
            if (packages.Count == 0)
            {
                return;
            }

            packages.Sort(StringComparer.Ordinal);
            groups.Add($"{verb} {string.Join(", ", packages)}");
        }
    }
}
