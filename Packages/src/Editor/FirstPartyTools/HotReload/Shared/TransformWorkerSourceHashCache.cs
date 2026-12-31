using System;
using System.Collections.Generic;
using System.IO;

using Debug = UnityEngine.Debug;

using io.github.hatayama.UnityCliLoop.ToolContracts;

namespace io.github.hatayama.UnityCliLoop.FirstPartyTools
{
    /// <summary>
    /// Gives the hash of the worker sources and reads them again only when a path, a size or a
    /// write time differs from the last call. Not thread-safe: one caller at a time.
    /// </summary>
    internal sealed class TransformWorkerSourceHashCache
    {
        // Two writes within one tick of the file system leave the same write time, and FAT, the
        // coarsest one Unity runs on, has ticks of two seconds.
        private static readonly TimeSpan CoarsestWriteTimeTick = TimeSpan.FromSeconds(2);

        private SourceStamp[] _stamps;
        private byte[] _hash;

        /// <summary>The hash over the names and the contents of the sources, in the given order.</summary>
        public byte[] GetHash(IReadOnlyList<string> sourcePaths)
        {
            Debug.Assert(sourcePaths != null, "sourcePaths must not be null.");

            // Why the stamps before the contents: a source written in between then differs from its
            // stamp on the next call instead of passing as already read.
            SourceStamp[] stamps = ReadStamps(sourcePaths);
            if (_hash != null && AreEqual(_stamps, stamps))
            {
                return _hash;
            }

            bool canRemember = AreSettled(stamps, DateTime.UtcNow);
            byte[] hash = TransformWorkerBootstrap.HashWorkerSourceFiles(sourcePaths);
            _stamps = stamps;
            _hash = canRemember ? hash : null;
            return hash;
        }

        private static SourceStamp[] ReadStamps(IReadOnlyList<string> sourcePaths)
        {
            SourceStamp[] stamps = new SourceStamp[sourcePaths.Count];
            for (int index = 0; index < stamps.Length; index++)
            {
                FileInfo file = new FileInfo(EditorFileSystemPath.GetFileSystemPath(sourcePaths[index]));
                stamps[index] = new SourceStamp(sourcePaths[index], file.Length, file.LastWriteTimeUtc);
            }

            return stamps;
        }

        // Whether a later write to any source is sure to change its write time. Editing a worker
        // source reloads no domain, so nothing else would drop a hash that has become wrong.
        private static bool AreSettled(SourceStamp[] stamps, DateTime nowUtc)
        {
            foreach (SourceStamp stamp in stamps)
            {
                if (nowUtc - stamp.LastWriteTimeUtc < CoarsestWriteTimeTick)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool AreEqual(SourceStamp[] left, SourceStamp[] right)
        {
            if (left.Length != right.Length)
            {
                return false;
            }

            for (int index = 0; index < left.Length; index++)
            {
                if (!left[index].IsSameAs(right[index]))
                {
                    return false;
                }
            }

            return true;
        }

        private readonly struct SourceStamp
        {
            private readonly string _path;
            private readonly long _length;

            public SourceStamp(string path, long length, DateTime lastWriteTimeUtc)
            {
                _path = path;
                _length = length;
                LastWriteTimeUtc = lastWriteTimeUtc;
            }

            public DateTime LastWriteTimeUtc { get; }

            public bool IsSameAs(SourceStamp other)
            {
                return string.Equals(_path, other._path, StringComparison.Ordinal)
                    && _length == other._length
                    && LastWriteTimeUtc == other.LastWriteTimeUtc;
            }
        }
    }
}
