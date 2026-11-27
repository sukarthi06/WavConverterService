using Azure.Storage.Blobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IO;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using RecordingGrpcService.Grpc.Protos;
using Serilog;
using WavConverterService.Infrastructure.Interfaces;
using WavConverterService.Infrastructure.Services;

namespace WavConverterService.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddGrpcClient<RecordingService.RecordingServiceClient>(o =>
        {
            o.Address = new Uri(configuration["RecordingGrpcService:Address"]!);
        });
                
        services.AddSingleton<IMessageConsumer>(sp =>
            RabbitMqConsumer.CreateAsync(
                sp.GetRequiredService<IConfiguration>(),
                sp.GetRequiredService<ILogger<RabbitMqConsumer>>()
            ).GetAwaiter().GetResult());

        services.AddSingleton<IMessagePublisher>(sp =>
            RabbitMqPublisher.CreateAsync(
                sp.GetRequiredService<IConfiguration>(),
                sp.GetRequiredService<ILogger<RabbitMqPublisher>>()
            ).GetAwaiter().GetResult());

        // AddInfrastructure — single shared manager for the whole service, as recommended by the library
        services.AddSingleton<RecyclableMemoryStreamManager>(_ =>
            new RecyclableMemoryStreamManager(new RecyclableMemoryStreamManager.Options
            {
                // Tune to your chunk size (4MB) so blocks come from the pool at the
                // size you'll actually request, rather than being composed from
                // many smaller pooled segments.
                BlockSize = 1024 * 1024,          // 1MB pooled blocks
                LargeBufferMultiple = 1024 * 1024,
                MaximumBufferSize = 8 * 1024 * 1024,
                AggressiveBufferReturn = true
            }));

        // AddInfrastructure
        services.Configure<AzureBlobStorageOptions>(
            configuration.GetSection(AzureBlobStorageOptions.SectionName));
        services.AddSingleton<BlobServiceClient>(sp =>
            new BlobServiceClient(configuration["Azure:StorageConnectionString"]));
        services.AddScoped<IAudioObjectStorage, AzureAudioObjectStorage>();

        return services;
    }
    public static void AddHostInfrastructure(
        this IHostBuilder hostBuilder,
        IConfiguration configuration)
    {
        hostBuilder.UseSerilog((context, services, loggerConfiguration) =>
        {
            loggerConfiguration
                .ReadFrom.Configuration(configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext();
        });
    }
    public static IServiceCollection AddObservability(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Treats an empty setting the same as a missing one.
        string? Setting(string key) =>
            string.IsNullOrWhiteSpace(configuration[key]) ? null : configuration[key];

        var otlpEndpoint = Setting("Otlp:Endpoint") ?? "http://localhost:4317";
        var otlpProtocol = Setting("Otlp:Protocol") ?? "grpc";
        var otlpHeaders = Setting("Otlp:Headers");
        var serviceName = Setting("Serilog:Properties:Application") ?? "WavConverterService";
        var exportProtocol = otlpProtocol.Equals("http/protobuf", StringComparison.OrdinalIgnoreCase)
            ? OtlpExportProtocol.HttpProtobuf
            : OtlpExportProtocol.Grpc;

        var tracesEndpoint = new Uri(Setting("Otlp:TracesEndpoint") ?? otlpEndpoint);
        var metricsEndpoint = new Uri(Setting("Otlp:MetricsEndpoint") ?? otlpEndpoint);

        void ConfigureTraceExporter(OtlpExporterOptions otlp)
        {
            otlp.Endpoint = tracesEndpoint;
            otlp.Protocol = exportProtocol;
            if (otlpHeaders is not null)
                otlp.Headers = otlpHeaders;
        }

        void ConfigureMetricExporter(OtlpExporterOptions otlp)
        {
            otlp.Endpoint = metricsEndpoint;
            otlp.Protocol = exportProtocol;
            if (otlpHeaders is not null)
                otlp.Headers = otlpHeaders;
        }

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(serviceName: serviceName))
            .WithTracing(tracing => tracing
                .AddHttpClientInstrumentation()
                .AddOtlpExporter(ConfigureTraceExporter))
            .WithMetrics(metrics => metrics
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddOtlpExporter(ConfigureMetricExporter));

        return services;
    }
}
