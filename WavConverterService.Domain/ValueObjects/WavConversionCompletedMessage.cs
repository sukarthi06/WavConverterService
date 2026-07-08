namespace WavConverterService.Domain.ValueObjects;

public record WavConversionCompletedMessage(
    string RecordingId,
    DateTimeOffset CompletedAt);
