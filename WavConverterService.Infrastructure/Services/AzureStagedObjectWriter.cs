using Azure.Storage.Blobs;
using Microsoft.Extensions.Logging;
using WavConverterService.Infrastructure.Interfaces;

namespace WavConverterService.Infrastructure.Services;
/// <summary>
/// Writes chunks to a blob write stream from <c>BlobClient.OpenWriteAsync</c>.
/// The SDK buffers, encrypts (when client-side encryption is on), uploads the
/// blocks and commits the block list when the stream is disposed.
/// </summary>
public sealed class AzureStagedObjectWriter(
        BlobClient blobClient,
        Stream writeStream,
        ILogger logger) : IStagedObjectWriter
{
    private long _bytesWritten;
    private bool _committed;

    public async Task StageAsync(ReadOnlyMemory<byte> chunk, CancellationToken ct)
    {
        await writeStream.WriteAsync(chunk, ct);
        _bytesWritten += chunk.Length;

        logger.LogDebug("Wrote {Bytes} bytes ({Total} total) to blob {Blob}",
            chunk.Length, _bytesWritten, blobClient.Name);
    }

    public async Task CommitAsync(CancellationToken ct)
    {
        // Disposing the SDK write stream uploads the last block, finalizes the
        // encryption, and commits the block list - this is the real commit.
        await writeStream.DisposeAsync();
        _committed = true;

        logger.LogInformation("Committed {Bytes} bytes to blob {Blob}",
            _bytesWritten, blobClient.Name);
    }

    public async ValueTask DisposeAsync()
    {
        if (_committed)
            return;

        // Do NOT dispose the write stream here - that would commit a partial blob.
        // OpenWriteAsync(overwrite: true) already created an empty blob at open,
        // so delete it to leave nothing behind, as the old block-staging writer did.
        logger.LogWarning(
            "AzureStagedObjectWriter disposed without commit for blob {Blob} - " +
            "discarding {Bytes} uncommitted bytes.",
            blobClient.Name, _bytesWritten);

        try
        {
            await blobClient.DeleteIfExistsAsync();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to delete uncommitted blob {Blob}", blobClient.Name);
        }
    }
}