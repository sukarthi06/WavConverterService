using RecordingGrpcService.Grpc.Protos;
using WavConverterService.Domain.Entities;
using WavConverterService.Domain.ValueObjects;
using WavConverterService.Infrastructure.Interfaces;
using WavConverterService.Infrastructure.Mappers;

namespace WavConverterService.Infrastructure.Grpc;

public class GrpcRecordingSessionClient(RecordingService.RecordingServiceClient client,
    RecordingMapper mapper) : IRecordingSessionClient
{    
    public async Task<RecordingSession> GetRecordingSessionAsync(Guid recordingId, CancellationToken ct)
    {
        var response = await client.GetRecordingSessionAsync(
            new GetRecordingSessionRequest { RecordingId = recordingId.ToString() },
            cancellationToken: ct);
        return mapper.ToDomain(response.RecordingSession);
    }
    public async Task<bool> UpdateWavPathAsync(RecordingId recordingId, string wavPath, CancellationToken ct)
    {        
        var response = await client.UpdateWavPathAsync(
            new UpdateWavPathRequest { RecordingId = mapper.MapRecordingId(recordingId), WavPath = wavPath },
            cancellationToken: ct);
        return response.IsSuccess;
    }
}
