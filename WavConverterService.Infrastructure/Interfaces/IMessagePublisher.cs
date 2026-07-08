namespace WavConverterService.Infrastructure.Interfaces;

public interface IMessagePublisher
{
    Task PublishAsync<T>(T message, CancellationToken ct);
}
