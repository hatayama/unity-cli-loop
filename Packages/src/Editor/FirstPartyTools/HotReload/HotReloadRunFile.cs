using System;
using System.Collections.Generic;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// One file a run worked on, requested or brought along, with the content it was read with and
    /// whether the run changed the running code for it.
    /// </summary>
    internal sealed class HotReloadRunFile
    {
        /// <param name="projectRelativePath">The path of the script with forward slashes.</param>
        /// <param name="contentSha256">The hash of the bytes the run read, or null when it ended before reading them.</param>
        /// <param name="isChanged">Whether the run changed the running code to match the file, by applying edits or by taking earlier ones off.</param>
        /// <param name="unappliedEdits">Names the edits of the file that wait for a compile, whether the other edits are live or not.</param>
        /// <param name="refusedAssemblyName">The assembly of the file when the run applied nothing of it because it refused at least one of its files, and null otherwise.</param>
        internal HotReloadRunFile(
            string projectRelativePath,
            string contentSha256,
            bool isChanged,
            IReadOnlyList<string> unappliedEdits = null,
            string refusedAssemblyName = null)
        {
            if (string.IsNullOrEmpty(projectRelativePath))
            {
                throw new ArgumentException("A file of a run needs its path.", nameof(projectRelativePath));
            }

            ProjectRelativePath = projectRelativePath;
            ContentSha256 = contentSha256;
            IsChanged = isChanged;
            UnappliedEdits = unappliedEdits ?? Array.Empty<string>();
            RefusedAssemblyName = refusedAssemblyName;
        }

        internal string ProjectRelativePath { get; }

        internal string ContentSha256 { get; }

        internal bool IsChanged { get; }

        internal IReadOnlyList<string> UnappliedEdits { get; }

        internal string RefusedAssemblyName { get; }
    }
}
