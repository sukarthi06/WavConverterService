using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using System.Text.Json;
using WavConverterService.Infrastructure.Interfaces;

namespace WavConverterService.Infrastructure.Services;

/// <summary>
/// Publishes to a fanout exchange rather than a single queue.
/// This publisher only declares the exchange; each
/// consuming service is responsible for declaring and binding its own queue.
/// </summary>
public class RabbitMqPublisher(
        IConnection connection,
        ILogger<RabbitMqPublisher> logger) : IMessagePublisher, IAsyncDisposable
{
    private const string ExchangeName = "wavconversion.completed";

    public static async Task<RabbitMqPublisher> CreateAsync(
    IConfiguration config,
    ILogger<RabbitMqPublisher> logger)
    {
        var host = config["RabbitMQ:Host"] ?? throw new InvalidOperationException("Configuration value 'RabbitMQ:Host' is missing.");
        var port = int.Parse(config["RabbitMQ:Port"] ?? "5672");
        var virtualHost = config["RabbitMQ:VirtualHost"];
        virtualHost = string.IsNullOrWhiteSpace(virtualHost) ? "/" : virtualHost;

        try
        {
            var factory = new ConnectionFactory
            {
                HostName = host,
                Port = port,
                VirtualHost = virtualHost,
                UserName = config["RabbitMQ:Username"] ??
                    throw new InvalidOperationException("Configuration value 'RabbitMQ:Username' is missing."),
                Password = config["RabbitMQ:Password"] ??
                    throw new InvalidOperationException("Configuration value 'RabbitMQ:Password' is missing.")
            };

            // CloudAMQP/LavinMQ require TLS on the standard AMQPS port.
            if (port == 5671)
            {
                factory.Ssl = new SslOption { Enabled = true, ServerName = host };
            }

            var connection = await factory.CreateConnectionAsync();

            using (var setupChannel = await connection.CreateChannelAsync())
            {
                // Fanout ignores routing key entirely - every bound queue gets
                // a copy. Declaring the exchange is this publisher's only
                // setup responsibility; queues are declared and bound by
                // each consuming service independently.
                await setupChannel.ExchangeDeclareAsync(
                    exchange: ExchangeName,
                    type: ExchangeType.Fanout,
                    durable: true,
                    autoDelete: false);
            }

            logger.LogInformation(
                "Connected to RabbitMQ at {Host}:{Port}, exchange '{Exchange}' ready",
                host, port, ExchangeName);

            return new RabbitMqPublisher(connection, logger);
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex,
                "Failed to connect to RabbitMQ at {Host}:{Port}. " +
                "Ensure RabbitMQ is running and configuration is correct",
                host, port);
            throw;
        }
    }

    public async Task PublishAsync<T>(T message, CancellationToken ct)
    {
        var messageType = typeof(T).Name;

        try
        {
            logger.LogDebug("Publishing {MessageType} to exchange '{Exchange}'...",
                messageType, ExchangeName);

            using var channel = await connection.CreateChannelAsync(cancellationToken: ct);

            var body = JsonSerializer.SerializeToUtf8Bytes(message);
            var props = new BasicProperties { Persistent = true };

            await channel.BasicPublishAsync(
                exchange: ExchangeName,
                routingKey: string.Empty,   // ignored by fanout exchanges
                mandatory: false,
                basicProperties: props,
                body: body,
                cancellationToken: ct);

            logger.LogInformation(
                "Published {MessageType} to exchange '{Exchange}' successfully. Payload: {@Message}",
                messageType, ExchangeName, message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "Failed to publish {MessageType} to exchange '{Exchange}'",
                messageType, ExchangeName);
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        logger.LogInformation("Closing RabbitMQ connection...");
        await connection.CloseAsync();
        logger.LogInformation("RabbitMQ connection closed");
    }
}
//await channel.QueueDeclareAsync(queue: "wavconversion.completed.service-a", durable: true, exclusive: false, autoDelete: false);
//await channel.QueueBindAsync(queue: "wavconversion.completed.service-a", exchange: "wavconversion.completed", routingKey: string.Empty);