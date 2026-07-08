using WavConverterService.Domain.Entities;
using WavConverterService.Domain.ValueObjects;

namespace WavConverterService.Application.Interfaces;

public interface IRecordingSessionService
{
    Task<RecordingSession> GetRecordingSessionAsync(Guid recordingId, CancellationToken ct);
    Task<string> GetRecordingStoragePath(Guid recordingId, CancellationToken ct);
    Task<bool> UpdateWavPathAsync(RecordingId recordingId, string wavPath, CancellationToken ct);
}
