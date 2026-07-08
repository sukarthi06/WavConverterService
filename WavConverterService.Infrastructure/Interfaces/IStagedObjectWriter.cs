namespace WavConverterService.Infrastructure.Interfaces;

/// <summary>
/// Stages chunks of data for upload, then commits them as one object.
/// Maps to Azure's stage-block/commit-block-list flow, and equally to S3's
/// upload-part/complete-multipart-upload flow - both are "stage then commit".
/// </summary>
public interface IStagedObjectWriter : IAsyncDisposable
{
    /// <summary>
    /// Stages one chunk. Chunks must later be committed in the same order
    /// they were staged.
    /// </summary>
    Task StageAsync(ReadOnlyMemory<byte> chunk, CancellationToken ct);

    /// <summary>
    /// Commits all staged chunks as the final object. Must be called exactly
    /// once, after all chunks are staged.
    /// </summary>
    Task CommitAsync(CancellationToken ct);
}
