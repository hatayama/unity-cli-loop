using System;
using System.IO;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// One script on disk as it was judged last, and whether it was written since.
    /// </summary>
    /// <remarks>
    /// Why the file object is kept: asking it again creates no garbage, and a look that repeats
    /// several times a second would otherwise make the running game stutter with collections.
    /// </remarks>
    internal sealed class HotReloadWatchedScript
    {
        private const long LengthOfMissingFile = -1;
        private const long LengthOfUnjudgedFile = -2;

        private readonly FileInfo _file;
        private long _judgedLength = LengthOfUnjudgedFile;
        private DateTime _judgedWriteTimeUtc;
        private bool _isUnreadable;
        private long _length;
        private DateTime _writeTimeUtc;

        /// <param name="projectRoot">The absolute root of the project.</param>
        /// <param name="path">Project-relative, with forward slashes.</param>
        internal HotReloadWatchedScript(string projectRoot, string path)
        {
            Path = path;
            _file = new FileInfo(System.IO.Path.Combine(projectRoot, path.Replace('/', System.IO.Path.DirectorySeparatorChar)));
        }

        internal string Path { get; }

        internal string AbsolutePath => _file.FullName;

        /// <summary>Whether the file was there when it was judged last.</summary>
        internal bool Exists => _judgedLength >= 0;

        /// <summary>When the file was written, as of the last judgement.</summary>
        internal DateTime WriteTimeUtc => _judgedWriteTimeUtc;

        /// <summary>
        /// The hash of what the script holds, or null while it holds what the last compile read. For
        /// a script that could not be read it names the write instead.
        /// </summary>
        internal string ChangedContentHash { get; private set; }

        /// <summary>
        /// The hash of what the script holds while it holds what the last compile read, or null as long as
        /// nobody had a use for it.
        /// </summary>
        internal string CompiledContentHash { get; private set; }

        /// <summary>Whether the file was there at the last <see cref="WasTouched"/>.</summary>
        internal bool WasThere => _length >= 0;

        /// <summary>
        /// Looks at the file and returns whether it was written, created or deleted since it was
        /// judged last, or could not be read then.
        /// </summary>
        internal bool WasTouched()
        {
            _file.Refresh();
            _length = _file.Exists ? _file.Length : LengthOfMissingFile;
            _writeTimeUtc = _length >= 0 ? _file.LastWriteTimeUtc : default;
            return _isUnreadable || _length != _judgedLength || _writeTimeUtc != _judgedWriteTimeUtc;
        }

        /// <summary>
        /// Takes over the result of comparing the file with the last compile. It holds until the
        /// file is touched after the look that led to it: a write during the comparison has already
        /// moved the file on from what that look saw.
        /// </summary>
        internal void Judge(string changedContentHash)
        {
            _judgedLength = _length;
            _judgedWriteTimeUtc = _writeTimeUtc;
            _isUnreadable = false;
            ChangedContentHash = changedContentHash;
            CompiledContentHash = null;
        }

        /// <summary>
        /// Keeps the hash of a script that was judged to hold what the last compile read. It holds as long
        /// as that judgement.
        /// </summary>
        internal void KeepCompiledContentHash(string contentHash)
        {
            CompiledContentHash = contentHash;
        }

        /// <summary>
        /// Takes the script for changed although it cannot be read now. Why not for unchanged: a
        /// command would then run on the old code without a word, while a reload either can read the
        /// script by then or says why it is not live.
        /// </summary>
        internal void JudgeUnreadable()
        {
            Judge("unreadable, " + _length + " bytes written at " + _writeTimeUtc.Ticks);
            _isUnreadable = true;
        }
    }
}
