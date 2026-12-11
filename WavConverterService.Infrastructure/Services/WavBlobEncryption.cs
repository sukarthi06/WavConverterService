using Azure.Storage;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Specialized;

namespace WavConverterService.Infrastructure.Services;

/// <summary>
/// Holds the SDK v2 client-side encryption settings for converted WAV blobs.
/// Only destination blobs are encrypted; source PCM blobs are read as-is.
/// </summary>
public sealed class WavBlobEncryption(ClientSideEncryptionOptions? options)
{
    public bool IsEnabled => options is not null;

    /// <summary>
    /// Returns a copy of <paramref name="blobClient"/> that encrypts on upload
    /// (and decrypts on download), or the same client when encryption is off.
    /// </summary>
    public BlobClient Apply(BlobClient blobClient) =>
        options is null ? blobClient : blobClient.WithClientSideEncryptionOptions(options);
}