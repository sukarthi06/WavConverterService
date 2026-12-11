namespace WavConverterService.Infrastructure.Services;

/// <summary>
/// Settings for client-side (app-level) encryption of converted WAV blobs
/// using the Azure Storage SDK's encryption v2 (AES-256-GCM).
/// </summary>
public sealed class BlobEncryptionOptions
{
    public const string SectionName = "BlobEncryption";

    /// <summary>
    /// Only honoured in Local. Outside Local, WAV blobs are always encrypted and this value is ignored.
    /// </summary>
    public bool Enabled { get; init; }

    /// <summary>
    /// Key Vault key id of the key-encryption key, without a version,
    /// e.g. https://kv-stt-dev.vault.azure.net/keys/wav-kek.
    /// </summary>
    public string KeyId { get; init; } = string.Empty;
}