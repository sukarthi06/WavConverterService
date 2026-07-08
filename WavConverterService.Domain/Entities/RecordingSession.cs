using WavConverterService.Domain.Enums;
using WavConverterService.Domain.ValueObjects;

namespace WavConverterService.Domain.Entities;

public class RecordingSession
{
    public RecordingId RecordingId { get; set; } = default!;
    public RecordingStatus Status { get; set; } = default!;
    public DateTime StartedAt { get; set; } = default!;
    public DateTime? StoppedAt { get; set; }
    public string? StoragePath { get; set; }
    public string? WavPath { get; set; }
    public RecordingMetadata? RecordingMetadata { get; set; } = default!;
}
