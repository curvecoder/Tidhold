using System.Buffers.Binary;

namespace Tidhold.Tests.E2E;

/// <summary>Short songs for the tests: a quiet sine wave in an uncompressed WAV file, which every browser plays.</summary>
public static class Tone
{
    private const int SampleRate = 8000;
    private const int BytesPerSample = 2;
    private const int HeaderBytes = 44;

    public static byte[] Wav(double seconds, double frequency = 440)
    {
        var samples = (int)(seconds * SampleRate);
        var data = samples * BytesPerSample;
        var file = new byte[HeaderBytes + data];
        var span = file.AsSpan();
        "RIFF"u8.CopyTo(span);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..], HeaderBytes - 8 + data);
        "WAVEfmt "u8.CopyTo(span[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(span[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(span[22..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(span[24..], SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(span[28..], SampleRate * BytesPerSample);
        BinaryPrimitives.WriteInt16LittleEndian(span[32..], BytesPerSample);
        BinaryPrimitives.WriteInt16LittleEndian(span[34..], 8 * BytesPerSample);
        "data"u8.CopyTo(span[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(span[40..], data);
        for (var index = 0; index < samples; index++)
        {
            var value = (short)(short.MaxValue / 8 * Math.Sin(2 * Math.PI * frequency * index / SampleRate));
            BinaryPrimitives.WriteInt16LittleEndian(span[(HeaderBytes + (index * BytesPerSample))..], value);
        }

        return file;
    }
}
