using Azure.Storage.Blobs.Models;
using Azure.Storage.Blobs.Specialized;
using Microsoft.Extensions.Logging;
using Microsoft.IO;
using WavConverterService.Infrastructure.Interfaces;

namespace WavConverterService.Infrastructure.Services;
/// <summary>
/// Stages chunks as Azure blocks, then commits them as a single block blob.
/// Block IDs must all be the same length once base64-encoded, so they're
/// generated as zero-padded sequence numbers.
/// </summary>
public sealed class AzureStagedObjectWriter(
        BlockBlobClient blockBlobClient,
        RecyclableMemoryStreamManager streamManager,
        ILogger logger) : IStagedObjectWriter
{
    private readonly List<string> _blockIds = [];
    private int _sequence;
    private bool _committed;

    public async Task StageAsync(ReadOnlyMemory<byte> chunk, CancellationToken ct)
    {
        var blockId = Convert.ToBase64String(
            System.Text.Encoding.UTF8.GetBytes(_sequence.ToString("D32")));

        // Pooled buffer instead of `new MemoryStream(chunk.ToArray())` - at
        // 4MB per chunk that would otherwise allocate straight onto the LOH
        // on every single chunk, for every conversion in flight.
        await using var stream = streamManager.GetStream("stage-block", chunk.Span);
        await blockBlobClient.StageBlockAsync(blockId, stream, cancellationToken: ct);

        _blockIds.Add(blockId);
        _sequence++;

        logger.LogDebug("Staged block {Sequence} ({Bytes} bytes) for blob {Blob}",
            _sequence, chunk.Length, blockBlobClient.Name);
    }

    public async Task CommitAsync(CancellationToken ct)
    {
        // Without this, Azure stores the blob as application/octet-stream.
        var options = new CommitBlockListOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = "audio/wav" }
        };

        await blockBlobClient.CommitBlockListAsync(_blockIds, options, ct);
        _committed = true;

        logger.LogInformation("Committed {BlockCount} blocks to blob {Blob}",
            _blockIds.Count, blockBlobClient.Name);
    }

    public ValueTask DisposeAsync()
    {
        if (!_committed)
        {
            // Uncommitted staged blocks expire on their own after ~7 days per
            // Azure's garbage collection, so there's nothing to explicitly
            // clean up here - just flag it for visibility if it happens.
            logger.LogWarning(
                "AzureStagedObjectWriter disposed without commit for blob {Blob} - " +
                "{BlockCount} staged blocks will be garbage collected by Azure.",
                blockBlobClient.Name, _blockIds.Count);
        }

        return ValueTask.CompletedTask;
    }
}