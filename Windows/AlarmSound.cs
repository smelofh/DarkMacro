#pragma warning disable CS0618
using System;
using System.IO;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace PainelAtalhos;

internal sealed class AlarmSound : IDisposable
{
    private readonly AudioFileReader reader;
    private readonly WasapiOut output;

    private AlarmSound(AudioFileReader reader, WasapiOut output)
    {
        this.reader = reader;
        this.output = output;
    }

    public static AlarmSound? Play()
    {
        AudioFileReader? reader = null;
        WasapiOut? output = null;
        Stream? stream = null;
        try
        {
            stream = typeof(AlarmSound).Assembly.GetManifestResourceStream("AlarmClock.wav")
                ?? throw new FileNotFoundException("Som de alarme ausente.");
            reader = new AudioFileReader(stream);
            var volume = new VolumeSampleProvider(reader) { Volume = 0.9f };
            output = new WasapiOut();
            output.Init(new SampleToWaveProvider(new LoopingSampleProvider(volume, reader)));
            output.Play();
            return new AlarmSound(reader, output);
        }
        catch (Exception error)
        {
            Diagnostics.Record(error);
            try { output?.Dispose(); }
            finally { reader?.Dispose(); stream?.Dispose(); }
            return null;
        }
    }

    public void Dispose()
    {
        try { output.Dispose(); }
        finally { reader.Dispose(); }
    }
}

internal sealed class LoopingSampleProvider : ISampleProvider
{
    private readonly ISampleProvider source;
    private readonly AudioFileReader reader;
    private readonly int channels;
    private readonly long totalFrames;
    private readonly int fadeFrames;
    private long framePosition;

    public LoopingSampleProvider(ISampleProvider source, AudioFileReader reader)
    {
        this.source = source;
        this.reader = reader;
        WaveFormat = source.WaveFormat;
        channels = Math.Max(1, WaveFormat.Channels);
        var fileFrames = reader.WaveFormat.BlockAlign > 0 ? reader.Length / reader.WaveFormat.BlockAlign : 0;
        totalFrames = Math.Max(1, fileFrames);
        fadeFrames = (int)Math.Clamp(WaveFormat.SampleRate * 0.08, 1, Math.Max(1, totalFrames / 4));
    }

    public WaveFormat WaveFormat { get; }

    public int Read(float[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public int Read(Span<float> buffer)
    {
        int written = 0;
        bool retried = false;
        int count = buffer.Length;
        while (written < count)
        {
            if (framePosition >= totalFrames)
            {
                reader.Position = 0;
                framePosition = 0;
            }
            long remainingFrames = totalFrames - framePosition;
            int maxFloats = (int)Math.Min(count - written, remainingFrames * channels);
            if (maxFloats <= 0) break;
            int toRead = Math.Min(maxFloats, 4096);
            int read = source.Read(buffer.Slice(written, toRead));
            if (read <= 0)
            {
                if (retried) break;
                retried = true;
                reader.Position = 0;
                framePosition = 0;
                continue;
            }
            retried = false;
            ApplyFade(buffer.Slice(written, read), read);
            written += read;
            framePosition += read / channels;
        }
        return written;
    }

    private void ApplyFade(Span<float> buffer, int count)
    {
        int frames = count / channels;
        for (int f = 0; f < frames; f++)
        {
            long frame = framePosition + f;
            float gain = Math.Min(1f, Math.Min(frame / (float)fadeFrames, (totalFrames - frame) / (float)fadeFrames));
            gain = Math.Clamp(gain, 0f, 1f);
            int start = f * channels;
            for (int c = 0; c < channels; c++)
                buffer[start + c] *= gain;
        }
    }
}
