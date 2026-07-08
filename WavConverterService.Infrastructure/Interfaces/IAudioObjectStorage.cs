namespace WavConverterService.Infrastructure.Interfaces;

/// <summary>
/// Object storage abstraction for reading and writing large audio payloads
/// via chunked streaming. Deliberately vendor-neutral naming ("object", not
/// "blob") so an S3 implementation can be added later without renaming
/// anything Application depends on.
/// </summary>
public interface IAudioObjectStorage
{
    /// <summary>Byte length of the object at <paramref name="path"/>.</summary>
    Task<long> GetLengthAsync(string path, CancellationToken ct);

    /// <summary>
    /// Opens a stream for chunked reading. Callers control chunk size via
    /// their own read buffer - the stream itself does not load the object
    /// into memory.
    /// </summary>
    Task<Stream> OpenReadStreamAsync(string path, CancellationToken ct);

    /// <summary>
    /// Opens a staged writer for <paramref name="path"/>. Callers stage
    /// chunks incrementally, then commit once - this maps to Azure block
    /// blobs today and S3 multipart upload if that's added later.
    /// </summary>
    Task<IStagedObjectWriter> OpenStagedWriterAsync(string path, CancellationToken ct);
    /// <summary>
    /// Initializes any necessary state for staged writing. 
    /// For example, in Azure this ensures the destination container exists before staging blocks.
    /// </summary>
    Task InitStagedWriterAsync(CancellationToken ct);
}
