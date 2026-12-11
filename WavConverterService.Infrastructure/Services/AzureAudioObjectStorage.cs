using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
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
        WavBlobEncryption encryption,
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

    public async Task<IStagedObjectWriter> OpenStagedWriterAsync(string path, CancellationToken ct)
    {
        // Only the destination WAV is encrypted; source PCM is read as-is.
        var blobClient = encryption.Apply(blobServiceClient
            .GetBlobContainerClient(_options.DestinationContainer)
            .GetBlobClient(path));

        var writeStream = await blobClient.OpenWriteAsync(
            overwrite: true,
            new BlobOpenWriteOptions
            {
                // Without this, Azure stores the blob as application/octet-stream.
                HttpHeaders = new BlobHttpHeaders { ContentType = "audio/wav" },
                // Matches the 4MB chunks WavConversionService writes.
                BufferSize = 4 * 1024 * 1024
            },
            ct);

        logger.LogInformation("Opened {Mode} write stream for blob {Blob}",
            encryption.IsEnabled ? "encrypted" : "plain", path);

        return new AzureStagedObjectWriter(blobClient, writeStream, logger);
    }
}