using Azure.Identity;
using Azure.Security.KeyVault.Keys;
using Azure.Security.KeyVault.Keys.Cryptography;
using Azure.Storage;
using Azure.Storage.Blobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenTelemetry.Exporter;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using RecordingGrpcService.Grpc.Protos;
using Serilog;
using WavConverterService.Infrastructure.Grpc;
using WavConverterService.Infrastructure.Interfaces;
using WavConverterService.Infrastructure.Services;

namespace WavConverterService.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        #region Grpc

        services.AddOptions<GrpcAuthOptions>()
            .Bind(configuration.GetSection(GrpcAuthOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.Secret),
                "GrpcAuth:Secret is missing (Key Vault secret GrpcAuth--Secret).")
            .ValidateOnStart();
        services.AddTransient<GrpcSecretClientInterceptor>();

        services.AddGrpcClient<RecordingService.RecordingServiceClient>(o =>
        {
            o.Address = new Uri(configuration["RecordingGrpcService:Address"]!);
        })
        .AddInterceptor<GrpcSecretClientInterceptor>();

        #endregion

        #region RabbitMQ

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

        #endregion

        #region Blob
        // AddInfrastructure
        services.Configure<AzureBlobStorageOptions>(
            configuration.GetSection(AzureBlobStorageOptions.SectionName));
        services.AddSingleton<BlobServiceClient>(sp =>
            new BlobServiceClient(configuration["Azure:StorageConnectionString"]));

        services.AddScoped<IAudioObjectStorage, AzureAudioObjectStorage>();

        // App-level (SDK v2) encryption for converted WAV blobs
        services.AddOptions<BlobEncryptionOptions>()
            .Bind(configuration.GetSection(BlobEncryptionOptions.SectionName))
            .Validate<IHostEnvironment>(
                (options, env) => !IsEncryptionOn(options, env) || !string.IsNullOrWhiteSpace(options.KeyId),
                "BlobEncryption:KeyId is required. Encryption is always on outside Local, and on in Local when BlobEncryption:Enabled is true.")
            .ValidateOnStart();

        services.AddSingleton(sp =>
        {
            var settings = sp.GetRequiredService<IOptions<BlobEncryptionOptions>>().Value;
            var env = sp.GetRequiredService<IHostEnvironment>();

            return new WavBlobEncryption(
                IsEncryptionOn(settings, env) ? CreateEncryptionOptions(settings.KeyId, env) : null); // null = Local with Enabled=false only
        });
        #endregion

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

    // Local: follows BlobEncryption:Enabled (on/off for local testing).
    // Every other environment: always encrypts; BlobEncryption:Enabled is ignored even if present.
    private static bool IsEncryptionOn(BlobEncryptionOptions options, IHostEnvironment env)
        => env.IsEnvironment("Local") ? options.Enabled : true;

    private static ClientSideEncryptionOptions CreateEncryptionOptions(string keyId, IHostEnvironment env)
    {
        // Local runs on a dev machine, where there is never a managed identity. Skipping it
        // stops a failed managed-identity probe from ending the chain before az login / Visual Studio.
        var credential = env.IsEnvironment("Local")
            ? new DefaultAzureCredential(new DefaultAzureCredentialOptions
            {
                ExcludeManagedIdentityCredential = true,
                ExcludeWorkloadIdentityCredential = true
            })
            : new DefaultAzureCredential();

        // Resolve the current key version once at startup, so every blob records
        // the exact versioned key id that wrapped its data key. Old blobs stay
        // decryptable after wav-kek is rotated.
        var keyIdentifier = new KeyVaultKeyIdentifier(new Uri(keyId));
        var keyClient = new KeyClient(keyIdentifier.VaultUri, credential);
        KeyVaultKey key = keyClient.GetKey(keyIdentifier.Name, keyIdentifier.Version);

        return new ClientSideEncryptionOptions(ClientSideEncryptionVersion.V2_0)
        {
            KeyEncryptionKey = new CryptographyClient(key.Id, credential), // wraps each blob's data key
            KeyResolver = new KeyResolver(credential),                     // unwraps on download
            KeyWrapAlgorithm = KeyWrapAlgorithm.RsaOaep256.ToString()
        };
    }
}
