using System;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;

// Reads the assemblies a compilation references, and gives the same reference again until the file
// changes.
// Why kept between requests: a reference holds the whole file in native memory, which the garbage
// collector does not see and so frees late. With new references on every request a resident worker
// grew to several gigabytes. Roslyn also builds the symbols of an assembly again for every new one.
// Why nothing is dropped: compiling the project ends the worker, so the paths are the assemblies of
// one state of the project.
internal sealed class MetadataReferenceReader
{
    private readonly Dictionary<string, (WorkerFileStamp Stamp, MetadataReference Reference)> _known =
        new Dictionary<string, (WorkerFileStamp Stamp, MetadataReference Reference)>(StringComparer.Ordinal);

    // Null when the file does not exist. A file that is not an assembly gives a reference that the
    // compilation cannot bind.
    internal MetadataReference ReadOrNull(string path)
    {
        if (!WorkerFileStamp.TryRead(path, out WorkerFileStamp stamp))
        {
            return null;
        }

        if (_known.TryGetValue(path, out (WorkerFileStamp Stamp, MetadataReference Reference) known)
            && known.Stamp.IsSameAs(stamp))
        {
            return known.Reference;
        }

        MetadataReference reference = MetadataReference.CreateFromFile(path);
        if (stamp.IsSettled)
        {
            _known[path] = (stamp, reference);
        }

        return reference;
    }
}
