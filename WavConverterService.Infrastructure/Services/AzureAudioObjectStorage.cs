using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Specialized;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IO;
using WavConverterService.Infrastructure.Interfaces;

namespace WavConverterService.Infrastructure.Services;
/// <summary>
/// Azure Blob Storage implementation of IAudioObjectStorage. Source and
/// destination paths are resolved to blobs in containers configured for
/// this service (e.g. "raw-recordings" and "converted-wavs").
/// </summary>
public sealed class AzureAudioObjectStorage(
        BlobServiceClient blobServiceClient,
        IOptions<AzureBlobStorageOptions> options,
        RecyclableMemoryStreamManager streamManager,
        ILogger<AzureAudioObjectStorage> logger) : IAudioObjectStorage
{
    // TODO: make these configurable rather than hardcoded, once there's a
    // config section for source/destination container names.
    //private const string SourceContainer = "audio-captures";
    //private const string DestinationContainer = "converted-wavs";
    private readonly AzureBlobStorageOptions _options = options.Value;

    public async Task<long> GetLengthAsync(string path, CancellationToken ct)
    {
        var blobClient = blobServiceClient
            .GetBlobContainerClient(_options.SourceContainer)
            .GetBlobClient(path);

        var properties = await blobClient.GetPropertiesAsync(cancellationToken: ct);
        return properties.Value.ContentLength;
    }

    public async Task InitStagedWriterAsync(CancellationToken ct)
    {
        var container = blobServiceClient.GetBlobContainerClient(_options.DestinationContainer);
        try
        {            
            await container.CreateIfNotExistsAsync(cancellationToken: ct);
            logger.LogInformation("Ensured destination container {Container} exists", _options.DestinationContainer);
        }
        catch
        {
            logger.LogError("Failed to ensure destination container {Container} exists", _options.DestinationContainer);
            throw new InvalidOperationException("Failed to ensure destination container exists.");
        }        
    }

    public async Task<Stream> OpenReadStreamAsync(string path, CancellationToken ct)
    {
        var blobClient = blobServiceClient
            .GetBlobContainerClient(_options.SourceContainer)
            .GetBlobClient(path);

        // OpenReadAsync streams lazily from the blob rather than downloading
        // it into memory upfront - required given 600MB+ source sizes.
        return await blobClient.OpenReadAsync(cancellationToken: ct);
    }

    public Task<IStagedObjectWriter> OpenStagedWriterAsync(string path, CancellationToken ct)
    {
        var blockBlobClient = blobServiceClient
            .GetBlobContainerClient(_options.DestinationContainer)
            .GetBlockBlobClient(path);

        IStagedObjectWriter writer = new AzureStagedObjectWriter(blockBlobClient, streamManager, logger);        
        return Task.FromResult(writer);
    }
}