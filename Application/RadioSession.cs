namespace Radio.Application;

public record Reception(string Name, string Text, string Status, string Details, bool Stereo);
public interface ITuner
{
    // Interleaved s16le stereo, 48 kHz. Memory is valid until the next iteration.
    IAsyncEnumerable<ReadOnlyMemory<byte>> Receive(Station station, IProgress<Reception> display, CancellationToken token);
    Task<IReadOnlyList<Programme>> Scan(string channel, CancellationToken token);
}

public interface IAudioSink : IAsyncDisposable
{
    ValueTask Write(ReadOnlyMemory<byte> pcm, CancellationToken token);
}

public interface IAudioFactory
{
    IAudioSink OpenPlayer();
    IAudioSink OpenRecorder(string path);
}

public interface IPresetStore
{
    Presets Load(bool digital);
    void Save(Presets bank);
}

public sealed class RadioSession(ITuner tuner, IAudioFactory audio)
{
    public volatile int Volume = 50;
    public volatile string? RecordingPath;

    public async Task Scan(IEnumerable<string> channels, IProgress<string> progress,
        IProgress<IReadOnlyList<Programme>> results, CancellationToken token)
    {
        foreach (var channel in channels)
        {
            token.ThrowIfCancellationRequested();
            progress.Report(channel);
            results.Report(await tuner.Scan(channel, token));
        }
    }

    public async Task Play(Station station, IProgress<Reception> display, CancellationToken token)
    {
        await using var player = audio.OpenPlayer();
        IAudioSink? encoder = null;
        string? active = null;
        byte[] scaled = [];
        try
        {
            await foreach (var pcm in tuner.Receive(station, display, token))
            {
                var requested = RecordingPath;
                if (requested != active)
                {
                    var previous = encoder;
                    encoder = null;
                    if (previous != null) await previous.DisposeAsync();
                    encoder = requested == null ? null : audio.OpenRecorder(requested);
                    active = requested;
                }
                if (encoder != null) await encoder.Write(pcm, CancellationToken.None);
                if (scaled.Length < pcm.Length) scaled = new byte[pcm.Length];
                Scale(pcm.Span, scaled, Math.Clamp(Volume, 0, 100));
                await player.Write(scaled.AsMemory(0, pcm.Length), token);
            }
            token.ThrowIfCancellationRequested();
            throw new IOException("Receiver stopped producing audio.");
        }
        catch (IOException) when (token.IsCancellationRequested)
        {
            // Killing a native input process interrupts its pending pipe read.
            throw new OperationCanceledException(token);
        }
        finally
        {
            RecordingPath = null;
            if (encoder != null) await encoder.DisposeAsync();
        }
    }

    static void Scale(ReadOnlySpan<byte> input, Span<byte> output, int volume)
    {
        for (int i = 0; i < input.Length; i += 2)
        {
            var sample = System.Buffers.Binary.BinaryPrimitives.ReadInt16LittleEndian(input[i..]);
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(output[i..], (short)(sample * volume / 100));
        }
    }
}
