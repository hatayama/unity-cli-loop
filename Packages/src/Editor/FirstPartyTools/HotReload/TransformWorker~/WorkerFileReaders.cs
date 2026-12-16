// The readers that remember files from one request to the next. One instance serves one process,
// which handles one request at a time.
internal sealed class WorkerFileReaders
{
    internal GlobalUsingSourceReader GlobalUsingSources { get; } = new GlobalUsingSourceReader();

    internal MetadataReferenceReader MetadataReferences { get; } = new MetadataReferenceReader();
}
