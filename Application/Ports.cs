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
