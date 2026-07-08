using WavConverterService.Domain.Entities;
using WavConverterService.Domain.ValueObjects;

namespace WavConverterService.Infrastructure.Interfaces;

public interface IRecordingSessionClient
{
    Task<RecordingSession> GetRecordingSessionAsync(Guid recordingId, CancellationToken ct);
    Task<bool> UpdateWavPathAsync(RecordingId recordingId, string wavPath, CancellationToken ct);
}
