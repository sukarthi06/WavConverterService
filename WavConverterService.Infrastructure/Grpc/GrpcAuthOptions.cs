namespace WavConverterService.Infrastructure.Grpc;

public sealed class GrpcAuthOptions
{
    public const string SectionName = "GrpcAuth";

    public string Secret { get; init; } = string.Empty;
}