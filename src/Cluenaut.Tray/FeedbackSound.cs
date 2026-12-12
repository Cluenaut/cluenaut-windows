using System.IO;
using System.Media;

namespace Cluenaut.Tray;

/// <summary>A short sound that tells the user what a key press did, made in memory.</summary>
internal sealed class FeedbackSound : IDisposable
{
    private const int SampleRate = 44_100;

    private readonly MemoryStream _wave;
    private readonly SoundPlayer _player;

    private FeedbackSound(short[] samples)
    {
        _wave = new MemoryStream(ToWave(samples));
        _player = new SoundPlayer(_wave);
        _player.Load();
    }

    /// <summary>A capture was taken: two short clicks, like a camera shutter.</summary>
    public static FeedbackSound Shutter()
    {
        var samples = Silence(0.12);

        // The same noise every time.
        var noise = new Random(1);
        AddClick(samples, noise, start: 0.005, loudness: 0.5);
        AddClick(samples, noise, start: 0.065, loudness: 0.35);

        return new FeedbackSound(samples);
    }

    /// <summary>A capture failed: two low tones, the second one lower.</summary>
    public static FeedbackSound Error()
    {
        var samples = Silence(0.34);

        AddTone(samples, pitch: 220, start: 0.005, duration: 0.13);
        AddTone(samples, pitch: 165, start: 0.17, duration: 0.16);

        return new FeedbackSound(samples);
    }

    /// <summary>Starts the sound, without waiting for its end.</summary>
    public void Play() => _player.Play();

    public void Dispose()
    {
        _player.Dispose();
        _wave.Dispose();
    }

    private static short[] Silence(double duration) => new short[(int)(duration * SampleRate)];

    /// <summary>Adds a burst of noise that dies out within a few milliseconds.</summary>
    private static void AddClick(short[] samples, Random noise, double start, double loudness)
    {
        const double decay = 0.004;
        var first = (int)(start * SampleRate);
        var count = (int)(8 * decay * SampleRate);

        for (var i = 0; i < count && first + i < samples.Length; i++)
        {
            var level = loudness * Math.Exp(-i / (decay * SampleRate));
            samples[first + i] = (short)((noise.NextDouble() * 2 - 1) * level * short.MaxValue);
        }
    }

    /// <summary>Adds a tone, faded in and out so that it doesn't click.</summary>
    private static void AddTone(short[] samples, double pitch, double start, double duration)
    {
        const double loudness = 0.4;
        const double fade = 0.01;
        var first = (int)(start * SampleRate);
        var count = (int)(duration * SampleRate);

        for (var i = 0; i < count && first + i < samples.Length; i++)
        {
            var time = (double)i / SampleRate;
            var envelope = Math.Min(1, Math.Min(time, duration - time) / fade);
            var wave = Math.Sin(2 * Math.PI * pitch * time);
            samples[first + i] = (short)(wave * envelope * loudness * short.MaxValue);
        }
    }

    /// <summary>A WAV file of 16-bit mono samples.</summary>
    private static byte[] ToWave(short[] samples)
    {
        const int headerLength = 44;
        const short channels = 1;
        const short bitsPerSample = 16;
        const short blockLength = channels * bitsPerSample / 8;
        var dataLength = samples.Length * blockLength;

        using var file = new MemoryStream(headerLength + dataLength);
        using var writer = new BinaryWriter(file);

        writer.Write("RIFF"u8);
        writer.Write(headerLength - 8 + dataLength);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16); // The length of the format that follows.
        writer.Write((short)1); // Uncompressed samples.
        writer.Write(channels);
        writer.Write(SampleRate);
        writer.Write(SampleRate * blockLength);
        writer.Write(blockLength);
        writer.Write(bitsPerSample);
        writer.Write("data"u8);
        writer.Write(dataLength);

        foreach (var sample in samples)
        {
            writer.Write(sample);
        }

        writer.Flush();

        return file.ToArray();
    }
}
