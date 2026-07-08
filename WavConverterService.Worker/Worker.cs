using WavConverterService.Infrastructure.Interfaces;

namespace WavConverterService.Worker
{
    public class Worker(ILogger<Worker> logger, IMessageConsumer messageConsumer) : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            
            while (!stoppingToken.IsCancellationRequested)
            {
                
            }
            messageConsumer.MessageReceived += async consumed =>
            {
                try
                {
                    //await ConvertAsync(consumed.Payload, stoppingToken);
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
}
