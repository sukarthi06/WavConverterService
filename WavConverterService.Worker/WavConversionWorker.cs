using WavConverterService.Application.Interfaces;
using WavConverterService.Infrastructure.Interfaces;

namespace WavConverterService.Worker;

internal class WavConversionWorker(
    ILogger<Worker> logger,
    IMessageConsumer messageConsumer,
    IRecordingSessionService recordingSessionService,
    IWavConversionService wavConversionService) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        messageConsumer.MessageReceived += async consumed =>
        {
            try
            {
                var recordingSession = await recordingSessionService
                    .GetRecordingSessionAsync(consumed.Payload.RecordingId, stoppingToken);
                                
                await wavConversionService.ConvertAsync(recordingSession, stoppingToken);
                await messageConsumer.AcknowledgeAsync(consumed.DeliveryTag, stoppingToken);
            }
            catch
            {
                await messageConsumer.RejectAsync(consumed.DeliveryTag, stoppingToken);
                logger.LogError("Failed to process message with delivery tag {DeliveryTag}", consumed.DeliveryTag);
            }
        };

        await messageConsumer.StartConsumingAsync(stoppingToken);
    }
}
