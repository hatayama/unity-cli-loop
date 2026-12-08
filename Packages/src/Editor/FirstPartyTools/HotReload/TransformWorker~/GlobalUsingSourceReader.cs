using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

// Reads the sources of an assembly that may declare a global using, and remembers the ones that
// declare none, so a resident worker does not open every source of the assembly on every request.
internal sealed class GlobalUsingSourceReader
{
    // Why only the sources without one: what a global using means depends on the defines of the
    // request, while a text without such a line has none under any defines.
    private readonly Dictionary<string, WorkerFileStamp> _withoutGlobalUsing =
        new Dictionary<string, WorkerFileStamp>(StringComparer.Ordinal);

    // The text of the source, or null when the file does not exist or has no global using line.
    internal string ReadOrNull(string path)
    {
        if (!WorkerFileStamp.TryRead(path, out WorkerFileStamp stamp))
        {
            return null;
        }

        if (_withoutGlobalUsing.TryGetValue(path, out WorkerFileStamp known) && known.IsSameAs(stamp))
        {
            return null;
        }

        string text = File.ReadAllText(path, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        if (WorkerUsingCollector.FileContainsGlobalUsingLine(text))
        {
            return text;
        }

        if (stamp.IsSettled)
        {
            _withoutGlobalUsing[path] = stamp;
        }

        return null;
    }
}
