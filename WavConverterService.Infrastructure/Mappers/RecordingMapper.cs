using RecordingGrpcService.Grpc.Protos;
using Riok.Mapperly.Abstractions;
using WavConverterService.Domain.Entities;
using WavConverterService.Domain.ValueObjects;
using DomainRecordingStatus = WavConverterService.Domain.Enums.RecordingStatus;
using ProtoRecordingStatus = RecordingGrpcService.Grpc.Protos.RecordingStatus;

namespace WavConverterService.Infrastructure.Mappers;

[Mapper]
public partial class RecordingMapper : MapperBase
{
    // ---- RecordingSession ----    
    [MapProperty(nameof(RecordingSessionDto.Metadata), nameof(RecordingSession.RecordingMetadata))]
    [MapperIgnoreSource(nameof(RecordingSessionDto.TranscriptPath))]
    [MapperIgnoreSource(nameof(RecordingSessionDto.DiarizationPath))]
    [MapperIgnoreSource(nameof(RecordingSessionDto.UserId))]
    public partial RecordingSession ToDomain(RecordingSessionDto dto);

    [MapProperty(nameof(RecordingSession.RecordingMetadata), nameof(RecordingSessionDto.Metadata))]
    [MapperIgnoreTarget(nameof(RecordingSessionDto.TranscriptPath))]
    [MapperIgnoreTarget(nameof(RecordingSessionDto.DiarizationPath))]
    [MapperIgnoreTarget(nameof(RecordingSessionDto.UserId))]
    public partial RecordingSessionDto ToDto(RecordingSession entity);


    // ---- RecordingMetadata (matches by property name/type, no custom code needed) ----
    public partial RecordingMetadata ToDomain(RecordingMetadataDto dto);
    public partial RecordingMetadataDto ToDto(RecordingMetadata metadata);
    
    // ---- RecordingId (string <-> value object) ----
    public RecordingId MapRecordingId(string id) => RecordingId.Of(ParseGuid(id));
    public string MapRecordingId(RecordingId id) => id.Value.ToString();

    // ---- RecordingStatus (explicit — proto has an UNSPECIFIED value domain doesn't) ----
    private DomainRecordingStatus MapStatus(ProtoRecordingStatus status) => status switch
    {
        ProtoRecordingStatus.Started => DomainRecordingStatus.Started,
        ProtoRecordingStatus.Recording => DomainRecordingStatus.Recording,
        ProtoRecordingStatus.Completed => DomainRecordingStatus.Completed,
        ProtoRecordingStatus.Failed => DomainRecordingStatus.Failed,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown or unspecified recording status")
    };

    private ProtoRecordingStatus MapStatus(DomainRecordingStatus status) => status switch
    {
        DomainRecordingStatus.Started => ProtoRecordingStatus.Started,
        DomainRecordingStatus.Recording => ProtoRecordingStatus.Recording,
        DomainRecordingStatus.Completed => ProtoRecordingStatus.Completed,
        DomainRecordingStatus.Failed => ProtoRecordingStatus.Failed,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown recording status")
    };
}
