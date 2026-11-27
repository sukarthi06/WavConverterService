using WavConverterService.Application.Interfaces;
using WavConverterService.Infrastructure.Interfaces;

namespace WavConverterService.Worker;

internal class WavConversionWorker(
    ILogger<WavConversionWorker> logger,
    IMessageConsumer messageConsumer,
    IServiceScopeFactory scopeFactory) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        messageConsumer.MessageReceived += async consumed =>
        {
            try
            {
                // One scope per message, so scoped services are never shared between recordings.
                await using var scope = scopeFactory.CreateAsyncScope();

                var recordingSessionService = scope.ServiceProvider.GetRequiredService<IRecordingSessionService>();
                var wavConversionService = scope.ServiceProvider.GetRequiredService<IWavConversionService>();

                var recordingSession = await recordingSessionService
                    .GetRecordingSessionAsync(consumed.Payload.RecordingId, stoppingToken);

                await wavConversionService.ConvertAsync(recordingSession, stoppingToken);
                await messageConsumer.AcknowledgeAsync(consumed.DeliveryTag, stoppingToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex,
                    "Failed to process recording {RecordingId} with delivery tag {DeliveryTag}",
                    consumed.Payload.RecordingId, consumed.DeliveryTag);
                await messageConsumer.RejectAsync(consumed.DeliveryTag, stoppingToken);
            }
        };

        await messageConsumer.StartConsumingAsync(stoppingToken);
    }
}