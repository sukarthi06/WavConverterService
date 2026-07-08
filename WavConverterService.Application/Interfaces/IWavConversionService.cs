using WavConverterService.Domain.Entities;
using WavConverterService.Domain.ValueObjects;

namespace WavConverterService.Application.Interfaces;

public interface IWavConversionService
{
    Task ConvertAsync(RecordingSession recordingSession, CancellationToken ct);
}
