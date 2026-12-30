using System;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// One script whose content on disk is not the compiled one, or that holds its compiled content
    /// again while hot reload still goes by another one.
    /// </summary>
    public sealed class HotReloadSavedSource
    {
        private HotReloadSavedSource(
            string path,
            string contentId,
            double secondsSinceWritten,
            bool isBackAtCompiled,
            bool hadLiveChange)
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
            IsBackAtCompiled = isBackAtCompiled;
            HadLiveChange = hadLiveChange;
        }

        /// <summary>A script that holds something else than the last compile read.</summary>
        /// <param name="path">Project-relative, with forward slashes.</param>
        /// <param name="contentHash">The hash a reload gives for the same bytes, whenever they were written.</param>
        /// <param name="secondsSinceWritten">The age of the last write when the script was looked at; below zero when its time lies in the future.</param>
        public static HotReloadSavedSource Changed(string path, string contentHash, double secondsSinceWritten)
        {
            return new HotReloadSavedSource(
                path,
                contentHash,
                secondsSinceWritten,
                isBackAtCompiled: false,
                hadLiveChange: false);
        }

        /// <summary>
        /// A script that holds what the last compile read again, after hot reload has read another content.
        /// </summary>
        /// <param name="path">Project-relative, with forward slashes.</param>
        /// <param name="contentHash">The hash a reload gives for the same bytes, whenever they were written.</param>
        /// <param name="secondsSinceWritten">The age of the last write when the script was looked at; below zero when its time lies in the future.</param>
        /// <param name="hadLiveChange">Whether a change of the script was live when it was looked at, which a reload of this content takes off.</param>
        public static HotReloadSavedSource BackAtCompiled(
            string path,
            string contentHash,
            double secondsSinceWritten,
            bool hadLiveChange)
        {
            return new HotReloadSavedSource(path, contentHash, secondsSinceWritten, isBackAtCompiled: true, hadLiveChange);
        }

        public string Path { get; }

        /// <summary>
        /// The hash of what the script holds; for a script that cannot be read now, words that name the write.
        /// </summary>
        public string ContentId { get; }

        public double SecondsSinceWritten { get; }

        public bool IsBackAtCompiled { get; }

        /// <summary>
        /// Whether a reload of a script back at its compiled content changes the running code. Always false
        /// for the others, whose reload finds that out.
        /// </summary>
        /// <remarks>
        /// Why it is known from the look: a reload can take the change off and be refused all the same, and
        /// the next one, without the script that was the cause, finds nothing to take off any more.
        /// </remarks>
        public bool HadLiveChange { get; }
    }
}
