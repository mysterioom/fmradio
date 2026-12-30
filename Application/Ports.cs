namespace Radio.Application;

public record Reception(string Name, string Text, string Status, string Details, bool Stereo, int? FmTenths = null);

public interface ITuner
{
    int InputRate { get; set; }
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
    string OutputDevice { get; set; }
    IAudioSink OpenPlayer();
    IAudioSink OpenRecorder(string path);
}

public sealed class RadioSettings
{
    public Coordinates? ReceiverLocation { get; set; }
    public int SampleRate { get; set; } = 1_140_000;
    public string OutputDevice { get; set; } = "";
    public bool Digital { get; set; }
    public int FmTenths { get; set; } = 995;
    public string DabChannel { get; set; } = "5A";
    public string DabServiceId { get; set; } = "";
}

public interface IRadioSettingsStore
{
    RadioSettings LoadSettings();
    void SaveSettings(RadioSettings settings);
}

public interface IPresetStore
{
    Presets Load(bool digital);
    void Save(Presets bank);
}
