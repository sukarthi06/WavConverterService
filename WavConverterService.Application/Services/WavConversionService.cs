using Microsoft.Extensions.Logging;
using System.Buffers;
using System.Runtime.InteropServices;
using WavConverterService.Application.Interfaces;
using WavConverterService.Domain.Entities;
using WavConverterService.Domain.ValueObjects;
using WavConverterService.Infrastructure.Interfaces;

namespace WavConverterService.Application.Services;

/// <summary>
/// Orchestrates: read raw PCM from source in chunks, convert to 16-bit PCM if needed,
/// and stage a WAV file (header first) without buffering the whole recording in memory.
/// </summary>
public sealed class WavConversionService(
        IAudioObjectStorage storage,
        IMessagePublisher messagePublisher,
        IRecordingSessionService recordingSessionService,
        ILogger<WavConversionService> logger) : IWavConversionService
{
    // Must stay a multiple of 4 so a 32-bit sample is never split between chunks.
    private const int ChunkSizeBytes = 4 * 1024 * 1024;
    private const short OutputBitsPerSample = 16;

    public async Task ConvertAsync(
        RecordingSession recordingSession,
        CancellationToken ct)
    {
        // A repeated message must not convert again: opening the writer would replace the saved WAV,
        // and if the raw file was already cleaned up, both copies would be lost.
        if (!string.IsNullOrEmpty(recordingSession.WavPath))
        {
            logger.LogWarning(
                "RecordingId {RecordingId} already has WAV {WavPath}, skipping conversion and announcing it again",
                recordingSession.RecordingId, recordingSession.WavPath);

            // Announce again in case the earlier run stopped before announcing.
            await messagePublisher.PublishAsync<WavConversionCompletedMessage>(
                new WavConversionCompletedMessage(
                    RecordingId: recordingSession.RecordingId.Value.ToString(),
                    CompletedAt: DateTimeOffset.UtcNow), ct);
            return;
        }

        var sourcePath = recordingSession.StoragePath ?? throw new InvalidOperationException(
            $"Recording recordingId {recordingSession.RecordingId} has no storage path set.");
        var destinationPath = $"converts/{DateTime.UtcNow:yyyy-MM-dd}/{recordingSession.RecordingId.Value}.wav";

        var metadata = recordingSession.RecordingMetadata ?? throw new InvalidOperationException(
            $"Recording recordingId {recordingSession.RecordingId} has no audio metadata.");

        // 32-bit means float samples, which is what the browser sends.
        var convertFromFloat = metadata.BitsPerSample switch
        {
            32 => true,
            16 => false,
            _ => throw new NotSupportedException($"Unsupported PCM bit depth: {metadata.BitsPerSample}")
        };

        var outputFormat = new PcmFormat(
            SampleRateHz: metadata.SampleRate,
            Channels: (short)metadata.ChannelCount,
            BitsPerSample: OutputBitsPerSample);

        logger.LogInformation(
            "Starting WAV conversion for recordingId {RecordingId}: {Source} -> {Destination}",
            recordingSession.RecordingId, sourcePath, destinationPath);

        var sourceLength = await storage.GetLengthAsync(sourcePath, ct);
        var dataLength = convertFromFloat
            ? sourceLength / sizeof(float) * sizeof(short)
            : sourceLength;

        await using var reader = await storage.OpenReadStreamAsync(sourcePath, ct);

        await storage.InitStagedWriterAsync(ct);
        await using var writer = await storage.OpenStagedWriterAsync(destinationPath, ct);

        // Header is computable upfront since the output size follows from the source size
        var header = WavHeaderFactory.Create(dataLength, outputFormat);
        await writer.StageAsync(header, ct);

        var readBuffer = ArrayPool<byte>.Shared.Rent(ChunkSizeBytes);
        var convertBuffer = ArrayPool<byte>.Shared.Rent(ChunkSizeBytes / 2);
        long totalRead = 0;
        try
        {
            int bytesRead;

            // ReadAtLeastAsync fills the whole chunk except at the end of the stream.
            while ((bytesRead = await reader.ReadAtLeastAsync(
                       readBuffer.AsMemory(0, ChunkSizeBytes), ChunkSizeBytes, throwOnEndOfStream: false, ct)) > 0)
            {
                var output = convertFromFloat
                    ? convertBuffer.AsMemory(0, ConvertFloat32ToInt16(readBuffer.AsSpan(0, bytesRead), convertBuffer))
                    : readBuffer.AsMemory(0, bytesRead);

                await writer.StageAsync(output, ct);
                totalRead += bytesRead;

                logger.LogDebug(
                    "Processed {TotalRead}/{SourceLength} source bytes for recordingId {RecordingId}",
                    totalRead, sourceLength, recordingSession.RecordingId);
            }

            if (totalRead != sourceLength)
            {
                // The WAV header was written for sourceLength bytes, so this WAV would be broken.
                // Throwing skips the commit: the partial WAV is discarded and the raw file is kept.
                logger.LogError(
                    "Read {TotalRead} bytes but source length was {SourceLength} for recordingId {RecordingId} - " +
                    "WAV not saved.",
                    totalRead, sourceLength, recordingSession.RecordingId);

                throw new InvalidOperationException(
                    $"Read {totalRead} of {sourceLength} source bytes for recordingId {recordingSession.RecordingId}.");
            }
        }
        finally
        {
            // Rented arrays may contain leftover audio bytes - clear on return
            // since ArrayPool does not zero buffers itself.
            ArrayPool<byte>.Shared.Return(readBuffer, clearArray: true);
            ArrayPool<byte>.Shared.Return(convertBuffer, clearArray: true);
        }

        await writer.CommitAsync(ct);

        logger.LogInformation(
            "Completed WAV conversion for recordingId {RecordingId}: {SourceBytes} source bytes -> {DataBytes} bytes in {Destination}",
            recordingSession.RecordingId, totalRead, dataLength, destinationPath);

        var updateResponse = await recordingSessionService.UpdateWavPathAsync(recordingSession.RecordingId, destinationPath, ct);
        if (!updateResponse)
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
                CompletedAt: DateTimeOffset.UtcNow), ct);
    }

    /// <summary>Converts float samples in [-1, 1] to 16-bit PCM and returns the bytes written.</summary>
    private static int ConvertFloat32ToInt16(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        var samples = MemoryMarshal.Cast<byte, float>(source);
        var output = MemoryMarshal.Cast<byte, short>(destination);

        for (var i = 0; i < samples.Length; i++)
            output[i] = (short)(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue);

        return samples.Length * sizeof(short);
    }
}