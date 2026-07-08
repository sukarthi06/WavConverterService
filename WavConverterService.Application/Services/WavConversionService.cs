using Microsoft.Extensions.Logging;
using System.Buffers;
using WavConverterService.Application.Interfaces;
using WavConverterService.Domain.Entities;
using WavConverterService.Domain.ValueObjects;
using WavConverterService.Infrastructure.Interfaces;

namespace WavConverterService.Application.Services;

/// <summary>
/// Orchestrates: read raw PCM from source in chunks, prepend a WAV header
/// computed from the known source length, stream chunks straight through to
/// the destination without buffering the whole file in memory.
/// </summary>
public sealed class WavConversionService(
        IAudioObjectStorage storage,
        IMessagePublisher messagePublisher,
        IRecordingSessionService recordingSessionService,
        ILogger<WavConversionService> logger) : IWavConversionService
{
    // 4 MB strikes a reasonable balance between request overhead and memory
    // footprint for 600MB+ files - tune via config if needed later.
    private const int ChunkSizeBytes = 4 * 1024 * 1024;

    // TODO: source this from config or per-recording metadata once available,
    // rather than a fixed assumption. Placeholder: 16kHz mono 16-bit.
    private PcmFormat DefaultFormat = new(
        SampleRateHz: 16_000,
        Channels: 1,
        BitsPerSample: 16);

    public async Task ConvertAsync(
        RecordingSession recordingSession,
        CancellationToken ct)
    {
        var sourcePath = recordingSession.StoragePath ?? throw new InvalidOperationException(
            $"Recording recordingId {recordingSession.RecordingId} has no storage path set.");
        var destinationPath = $"converts/{DateTime.UtcNow:yyyy-MM-dd}/{recordingSession.RecordingId}.wav";

        logger.LogInformation(
            "Starting WAV conversion for recordingId {RecordingId}: {Source} -> {Destination}",
            recordingSession.RecordingId, sourcePath, destinationPath);

        var pcmLength = await storage.GetLengthAsync(sourcePath, ct);

        await using var reader = await storage.OpenReadStreamAsync(sourcePath, ct);
        
        await storage.InitStagedWriterAsync(ct);
        await using var writer = await storage.OpenStagedWriterAsync(destinationPath, ct);

        if (recordingSession.RecordingMetadata is not null)
        {
            DefaultFormat = new PcmFormat(
            SampleRateHz: recordingSession.RecordingMetadata!.SampleRate,
            Channels: (short)recordingSession.RecordingMetadata.ChannelCount,
            BitsPerSample: (short)recordingSession.RecordingMetadata.BitsPerSample);
        }        

        // Header is computable upfront since WAV = header + the PCM bytes
        var header = WavHeaderFactory.Create(pcmLength, DefaultFormat);
        await writer.StageAsync(header, ct);

        var buffer = ArrayPool<byte>.Shared.Rent(ChunkSizeBytes);
        long totalRead = 0;
        try
        {
            int bytesRead;

            while ((bytesRead = await reader.ReadAsync(buffer.AsMemory(0, ChunkSizeBytes), ct)) > 0)
            {
                await writer.StageAsync(buffer.AsMemory(0, bytesRead), ct);
                totalRead += bytesRead;

                logger.LogDebug(
                    "Staged {BytesRead} bytes ({TotalRead}/{PcmLength}) for recordingId {RecordingId}",
                    bytesRead, totalRead, pcmLength, recordingSession.RecordingId);
            }

            if (totalRead != pcmLength)
            {
                logger.LogWarning(
                    "Read {TotalRead} bytes but source length was {PcmLength} for recordingId {RecordingId} - " +
                    "source may have changed mid-read.",
                    totalRead, pcmLength, recordingSession.RecordingId);
            }
        }
        finally
        {
            // Rented arrays may contain leftover audio bytes from this read -
            // clear on return since ArrayPool does not zero buffers itself.
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }

        await writer.CommitAsync(ct);

        logger.LogInformation(
            "Completed WAV conversion for recordingId {RecordingId}: {TotalRead} PCM bytes -> {Destination}",
            recordingSession.RecordingId, totalRead, destinationPath);

        var updateResponse = await recordingSessionService.UpdateWavPathAsync(recordingSession.RecordingId, destinationPath, ct);
        if(!updateResponse)
        {
            logger.LogError(
                "Failed to update recordingId {RecordingId} with WAV path {Destination}",
                recordingSession.RecordingId, destinationPath);
            throw new InvalidOperationException(
                $"Failed to update recordingId {recordingSession.RecordingId} with WAV path {destinationPath}");
        }

        await messagePublisher.PublishAsync<WavConversionCompletedMessage>(
            new WavConversionCompletedMessage(
                RecordingId: recordingSession.RecordingId.Value.ToString(),
                CompletedAt: DateTimeOffset.UtcNow),ct);
    }
}