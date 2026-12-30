using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// One script whose content on disk is not the compiled one, or that hot reload changed before
    /// and that holds its compiled content again.
    /// </summary>
    public sealed class HotReloadSavedSource
    {
        // Why not the hash of the bytes: a script that is back at what Unity compiled needs its
        // changes taken off, whatever it held, and this name says so without a second flag that
        // could contradict the hash.
        private const string CompiledContentId = "compiled";

        private HotReloadSavedSource(string path, string contentId, double secondsSinceWritten)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new ArgumentException("A saved script needs its path.", nameof(path));
            }

            if (string.IsNullOrEmpty(contentId))
            {
                throw new ArgumentException("A saved script needs the identity of its content.", nameof(contentId));
            }

            Path = path;
            ContentId = contentId;
            SecondsSinceWritten = secondsSinceWritten;
        }

        /// <summary>A script that holds something else than the last compile read.</summary>
        /// <param name="path">Project-relative, with forward slashes.</param>
        /// <param name="contentHash">The same for the same bytes, whenever they were written.</param>
        /// <param name="secondsSinceWritten">The age of the last write when the script was looked at; below zero when its time lies in the future.</param>
        public static HotReloadSavedSource Changed(string path, string contentHash, double secondsSinceWritten)
        {
            return new HotReloadSavedSource(path, contentHash, secondsSinceWritten);
        }

        /// <summary>A script that hot reload changed and that holds what the last compile read again.</summary>
        public static HotReloadSavedSource BackAtCompiled(string path, double secondsSinceWritten)
        {
            return new HotReloadSavedSource(path, CompiledContentId, secondsSinceWritten);
        }

        public string Path { get; }

        public string ContentId { get; }

        public double SecondsSinceWritten { get; }

        public bool IsBackAtCompiled => ContentId == CompiledContentId;
    }
}
