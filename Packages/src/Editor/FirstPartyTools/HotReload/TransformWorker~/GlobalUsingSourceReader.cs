using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// Reads the sources of an assembly that may declare a global using, and remembers the ones that
// declare none, so a resident worker does not open every source of the assembly on every request.
// One instance serves one process, which handles one request at a time.
internal sealed class GlobalUsingSourceReader
{
    // Two writes within one tick of the file system leave the same write time, and FAT, the
    // coarsest one Unity runs on, has ticks of two seconds.
    private static readonly TimeSpan CoarsestWriteTimeTick = TimeSpan.FromSeconds(2);

    // Why only the sources without one: what a global using means depends on the defines of the
    // request, while a text without such a line has none under any defines.
    private readonly Dictionary<string, (long Length, DateTime LastWriteTimeUtc)> _withoutGlobalUsing =
        new Dictionary<string, (long Length, DateTime LastWriteTimeUtc)>(StringComparer.Ordinal);

    // The text of the source, or null when the file does not exist or has no global using line.
    internal string ReadOrNull(string path)
    {
        // Why the stamp before the text: a source written in between then differs from its stamp on
        // the next request instead of passing as already read.
        FileInfo file = new FileInfo(path);
        if (!file.Exists)
        {
            return null;
        }

        (long Length, DateTime LastWriteTimeUtc) stamp = (file.Length, file.LastWriteTimeUtc);
        if (_withoutGlobalUsing.TryGetValue(path, out (long Length, DateTime LastWriteTimeUtc) known) && known == stamp)
        {
            return null;
        }

        bool laterWriteChangesStamp = DateTime.UtcNow - stamp.LastWriteTimeUtc >= CoarsestWriteTimeTick;
        string text = File.ReadAllText(path, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        if (WorkerUsingCollector.FileContainsGlobalUsingLine(text))
        {
            return text;
        }

        if (laterWriteChangesStamp)
        {
            _withoutGlobalUsing[path] = stamp;
        }

        return null;
    }
}
