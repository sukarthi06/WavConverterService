using Microsoft.Extensions.Logging;
using WavConverterService.Application.Interfaces;
using WavConverterService.Domain.Entities;
using WavConverterService.Domain.ValueObjects;
using WavConverterService.Infrastructure.Interfaces;

namespace WavConverterService.Application.Services;

public class RecordingSessionService(IRecordingSessionClient recordingSessionClient,
    ILogger<RecordingSessionService> logger) : IRecordingSessionService
{
    public async Task<RecordingSession> GetRecordingSessionAsync(Guid recordingId, CancellationToken ct)
    {
        return await recordingSessionClient.GetRecordingSessionAsync(recordingId, ct);
    }

    public async Task<string> GetRecordingStoragePath(Guid recordingId, CancellationToken ct)
    {
        var recordingSession = await GetRecordingSessionAsync(recordingId, ct);

        if (recordingSession is null)
        {
            logger.LogWarning("Recording session not found for ID: {RecordingId}", recordingId);
            throw new InvalidOperationException("Recording session not found or storage path is not available.");
        }

        return recordingSession?.StoragePath ??
            throw new InvalidOperationException("Storage path is not available for the recordingId:{@RecordingId}.");
    }

    public async Task<bool> UpdateWavPathAsync(RecordingId recordingId, string wavPath, CancellationToken ct)
    {
        var response = await recordingSessionClient.UpdateWavPathAsync(recordingId, wavPath, ct);
        return response;
    }
}
