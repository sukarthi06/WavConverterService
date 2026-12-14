using Serilog;
using Serilog.Sinks.OpenTelemetry;
using WavConverterService.Application.Interfaces;
using WavConverterService.Application.Services;
using WavConverterService.Infrastructure;
using WavConverterService.Infrastructure.Grpc;
using WavConverterService.Infrastructure.Interfaces;
using WavConverterService.Infrastructure.Mappers;
using WavConverterService.Worker;
using WavConverterService.Worker.Security;

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();
builder.AddGrpcSecretFromKeyVault();

builder.Services.AddInfrastructure(builder.Configuration);
if (!builder.Environment.IsEnvironment("Local"))
{
    builder.Services.AddObservability(builder.Configuration);
}

#region Serilog
var otlpEndpoint = builder.Configuration["Otlp:Endpoint"] ?? "http://localhost:4317";
var otlpProtocol = builder.Configuration["Otlp:Protocol"] ?? "grpc";
var otlpHeaders = builder.Configuration["Otlp:Headers"];
var serviceName = builder.Configuration["Serilog:Properties:Application"] ?? "WavConverterService";
var serilogProtocol = otlpProtocol.Equals("http/protobuf", StringComparison.OrdinalIgnoreCase)
    ? OtlpProtocol.HttpProtobuf
    : OtlpProtocol.Grpc;

builder.Services.AddSerilog((services, loggerConfiguration) =>
{
    loggerConfiguration
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext();

    if (builder.Environment.IsEnvironment("Local"))
        return;

    loggerConfiguration.WriteTo.OpenTelemetry(options =>
    {
        options.Endpoint = otlpEndpoint;
        options.Protocol = serilogProtocol;
        options.ResourceAttributes = new Dictionary<string, object>
        {
            ["service.name"] = serviceName
        };
        if (!string.IsNullOrEmpty(otlpHeaders))
        {
            options.Headers = otlpHeaders
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(kv => kv.Split('=', 2))
                .ToDictionary(parts => parts[0].Trim(), parts => Uri.UnescapeDataString(parts[1].Trim()));
        }
    });
});
#endregion

builder.Services.AddHostedService<WavConversionWorker>();

builder.Services.AddSingleton<RecordingMapper>();
builder.Services.AddScoped<IRecordingSessionClient, GrpcRecordingSessionClient>();
builder.Services.AddScoped<IRecordingSessionService, RecordingSessionService>();
builder.Services.AddScoped<IWavConversionService, WavConversionService>();

var host = builder.Build();
host.Run();