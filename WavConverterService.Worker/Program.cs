using Serilog;
using WavConverterService.Application.Interfaces;
using WavConverterService.Application.Services;
using WavConverterService.Infrastructure;
using WavConverterService.Infrastructure.Grpc;
using WavConverterService.Infrastructure.Interfaces;
using WavConverterService.Infrastructure.Mappers;
using WavConverterService.Worker;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddHostedService<WavConversionWorker>();

#region Serilog
builder.Services.AddSerilog((services, loggerConfiguration) =>
{
    loggerConfiguration
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext();
});
#endregion

builder.Services.AddSingleton<RecordingMapper>();
builder.Services.AddScoped<IRecordingSessionClient, GrpcRecordingSessionClient>();
builder.Services.AddScoped<IRecordingSessionService, RecordingSessionService>();
builder.Services.AddScoped<IWavConversionService, WavConversionService>();

var host = builder.Build();
host.Run();
