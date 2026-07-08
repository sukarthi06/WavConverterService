using System.Text;
using WavConverterService.Domain.ValueObjects;

namespace WavConverterService.Application.Services;

/// <summary>
/// Builds a standard 44-byte canonical WAV header.
/// </summary>
public static class WavHeaderFactory
{
    public const int HeaderLength = 44;

    /// <summary>
    /// Builds the WAV header for PCM data of <paramref name="pcmDataLength"/> bytes.
    /// Since WAV = header + the raw PCM bytes unmodified, the data length must
    /// be known upfront (e.g. from the source blob's byte length) so the
    /// header's size fields are correct without needing to buffer the data.
    /// </summary>
    public static byte[] Create(long pcmDataLength, PcmFormat format)
    {
        if (pcmDataLength < 0)
            throw new ArgumentOutOfRangeException(nameof(pcmDataLength), "PCM data length cannot be negative.");

        var header = new byte[HeaderLength];
        using var stream = new MemoryStream(header);
        using var writer = new BinaryWriter(stream);

        // RIFF chunk descriptor
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write((uint)(36 + pcmDataLength));   // file size - 8
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));

        // fmt subchunk
        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write((uint)16);                     // fmt chunk size (16 = PCM)
        writer.Write((short)1);                      // audio format (1 = PCM)
        writer.Write(format.Channels);
        writer.Write((uint)format.SampleRateHz);
        writer.Write((uint)format.ByteRate);
        writer.Write(format.BlockAlign);
        writer.Write(format.BitsPerSample);

        // data subchunk
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write((uint)pcmDataLength);

        return header;
    }
}
