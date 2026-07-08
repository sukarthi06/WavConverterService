namespace WavConverterService.Domain.ValueObjects;

public record RecordingCompletedMessage
(
    Guid RecordingId,
    DateTime CompletedAt
);