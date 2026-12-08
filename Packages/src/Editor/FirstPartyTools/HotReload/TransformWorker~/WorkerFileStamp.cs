using System;
using System.IO;

// The size and the write time of a file. Equal stamps mean that the file did not change, as long as
// the earlier one was settled.
internal readonly struct WorkerFileStamp
{
    // Two writes within one tick of the file system leave the same write time, and FAT, the
    // coarsest one Unity runs on, has ticks of two seconds.
    private static readonly TimeSpan CoarsestWriteTimeTick = TimeSpan.FromSeconds(2);

    private readonly long _length;
    private readonly DateTime _lastWriteTimeUtc;

    private WorkerFileStamp(long length, DateTime lastWriteTimeUtc)
    {
        _length = length;
        _lastWriteTimeUtc = lastWriteTimeUtc;
        IsSettled = DateTime.UtcNow - lastWriteTimeUtc >= CoarsestWriteTimeTick;
    }

    // Whether every later write is sure to change the stamp. What was read from a file without a
    // settled stamp must not be kept for the next request.
    internal bool IsSettled { get; }

    // Take the stamp before reading the file: a write in between then shows as another stamp on the
    // next request instead of passing as already read. False when the file does not exist.
    internal static bool TryRead(string path, out WorkerFileStamp stamp)
    {
        // Why not left to FileInfo: the paths come from the request, and FileInfo throws on an empty one.
        FileInfo file = string.IsNullOrEmpty(path) ? null : new FileInfo(path);
        if (file == null || !file.Exists)
        {
            stamp = default;
            return false;
        }

        stamp = new WorkerFileStamp(file.Length, file.LastWriteTimeUtc);
        return true;
    }

    internal bool IsSameAs(WorkerFileStamp other)
    {
        return _length == other._length && _lastWriteTimeUtc == other._lastWriteTimeUtc;
    }
}
