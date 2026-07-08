namespace WavConverterService.Infrastructure.Services;

public sealed class AzureBlobStorageOptions
{
    public const string SectionName = "Azure";

    public required string SourceContainer { get; init; }
    public required string DestinationContainer { get; init; }
}
