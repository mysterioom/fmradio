using Radio.Infrastructure;
using System.Threading.Channels;
using Radio.Application;
using Radio;
using static System.Math;

static void Check(bool ok, string name)
{
    if (!ok)
    {
        throw new Exception(name);
    }

    Console.WriteLine("PASS " + name);
}

CheckRds();
CheckReceiver();
CheckChunkBoundaries();
CheckStorage();
await MobileReceiverTest.Run();
await CheckTransmitters();
static async Task CheckTransmitters()
{
    var folder = Directory.CreateTempSubdirectory();
    try
    {
        var registry = new UkeDirectory(folder.FullName);
        var frequency = new Fm(995);
        var snapshot = registry.Find(frequency);
        var origin = new Coordinates(53, 15);
        var candidates = TransmitterMatcher.Rank(snapshot.Sites, "RMF_FM", origin, snapshot.Published);
        Check(candidates.Length > 1 && candidates[0].Station.Site == "Kluczbork"
            && candidates[0].Station.ErpKw == 1 && candidates[0].NameMatches, "Offline UKE programme and ERP");
        var nearest = TransmitterMatcher.Rank(snapshot.Sites, null, origin, snapshot.Published)[0];
        Check(nearest.Station.Site == "Lipiany" && nearest.DistanceKm is > 4 and < 6
            && nearest.Bearing is > 280 and < 310, "DMS conversion, distance and bearing");
        Check(TransmitterMatcher.Rank(snapshot.Sites, null, null, DateOnly.MaxValue).Length == 0,
            "Expired permits excluded");
        using var http = new HttpClient(new IncompleteRegister());
        try
        {
            await new UkeDirectory(folder.FullName, http).Update(CancellationToken.None);
            throw new Exception("Accepted a truncated register.");
        }
        catch (InvalidDataException error) when (error.Message.StartsWith("Incomplete"))
        {
            Check(registry.Find(frequency).Sites.Count == snapshot.Sites.Count, "Failed update rolls back");
        }
        if (Environment.GetEnvironmentVariable("CHECK_UKE") == "1")
        {
            await new UkeDirectory(Path.Combine(folder.FullName, "live")).Update(CancellationToken.None);
            Check(new UkeDirectory(Path.Combine(folder.FullName, "live")).Find(frequency).Sites.Count > 0,
                "Live UKE download");
        }
    }
    finally
    {
        folder.Delete(true);
    }
}

await CheckAudioSession();
await CheckRetuneKeepsAudioOutput();
if (args.Contains("--audio"))
{
    if (Environment.GetEnvironmentVariable("SDL_AUDIODRIVER") == "dummy")
    {
        var outputs = FFmpegAudio.ListOutputs();
        foreach (string output in new[] { "", outputs.First() })
        {
            await using var player = new FFmpegAudio { OutputDevice = output }.OpenPlayer();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            byte[] block = new byte[3840];
            for (int i = 0; i < 175; i++)
            {
                await player.Write(block, timeout.Token);
            }
            Check(true, $"SDL playback for 3.5 seconds ({output})");
        }
    }
    await CheckAac();
}

static void CheckRds()
{
    var r = new Rds();
    r.Accept(1, 0x410, 0x0164, 0x41fb);
    Check(r.Name == "Ać" && r.Status.Contains("TA ●") && r.Status.Contains("AF 2"), "PS, TA, AF");
    r.Accept(1, 0x2000, 0x4142, 0x430d);
    Check(r.Text == "ABC", "2A terminator");
    r.Accept(1, 0x3000 | 22, 0, 0x4bd7);
    r.Accept(1, 22 << 11 | 8, 1 << 13 | 4, 0);
    Check(r.Tags.Trim() == "Title ABC", "RT+ ODA title");
    r.Accept(1, 0x2810, 1, 0x4445);
    Check(r.Text == "DE", "2B reset");
    r.Accept(2, 0, 0, 0);
    Check(r.Text == "" && r.Name == "", "PI change");

}

static void CheckReceiver()
{
    // Build a continuous FM carrier with alternating left-only/right-only tones,
    // a pilot, and differentially encoded biphase RDS.
    List<int> signs = [];
    int sign = 1;
    void Block(int word, int offset)
    {
        int code = word << 10;
        int rem = code;
        while (rem >= 1024)
            rem ^= 0x5b9 << (System.Numerics.BitOperations.Log2((uint)rem) - 10);
        code |= rem ^ offset;
        for (int j = 25; j >= 0; j--)
        {
            if (((code >> j) & 1) != 0)
            {
                sign = -sign;
            }
            signs.Add(sign);
        }
    }

    for (int j = 0; j < 20; j++)
    {
        Block(0x1234, 252);
        Block(j % 4, 408);
        Block(0, 360);
        Block(0x464d, 436);
    }

    var radio = new Receiver();
    double phase = 0;
    long left = 0, right = 0;
    byte[] iq = new byte[22800];
    short[] pcm = new short[960];
    for (int chunk = 0; chunk < 150; chunk++)
    {
        for (int j = 0; j < 11400; j++)
        {
            int n = 11400 * chunk + j;
            double t = 2 * PI * n / 1140000, p = 19000 * t;
            double tone = .23 * Sin(1000 * t);
            double data = signs[n / 960] * (n % 960 < 480 ? 1 : -1) * .04 * Cos(3 * p);
            phase += 2 * PI * 75000 / 1140000 * (tone * (1 + (chunk < 50 ? 1 : -1) * Sin(2 * p)) +
                (chunk < 100 ? .09 * Sin(p) : 0) + data);
            iq[2 * j] = (byte)Round(127.5 + 110 * Cos(phase));
            iq[2 * j + 1] = (byte)Round(127.5 + 110 * Sin(phase));
        }
        if (radio.Process(iq, pcm) != 960)
        {
            throw new Exception("sample rate");
        }
        if (chunk % 50 < 25)
        {
            continue;
        }
        for (int j = 0; j < 960; j += 2)
        {
            left += pcm[j] * pcm[j];
            right += pcm[j + 1] * pcm[j + 1];
        }
        if (chunk == 49)
        {
            Check(radio.Stereo && left > 100 * right, "left separation");
        }
        if (chunk == 99)
        {
            Check(radio.Stereo && right > 100 * left, "right separation");
        }
        if (chunk == 149)
        {
            Check(!radio.Stereo && left > 0 && Abs(left - right) < left / 100, "mono fallback");
        }
        if (chunk % 50 == 49)
        {
            left = right = 0;
        }
    }

    Check(radio.Station.Name == "FMFMFMFM", "IQ to RDS");

}

static void CheckChunkBoundaries()
{
    // A USB transfer can end in the middle of any decimation or pilot cycle.
    byte[] data = new byte[32_768];
    new Random(42).NextBytes(data);
    short[] reference = new short[1400];
    short[] split = new short[1400];
    int count = new Receiver().Process(data, reference);
    var receiver = new Receiver();
    int written = 0;
    for (int i = 0; i < data.Length; i += 194)
    {
        var chunk = data.AsSpan(i, Min(194, data.Length - i));
        written += receiver.Process(chunk, split.AsSpan(written));
    }

    Check(written == count && reference.SequenceEqual(split), "Continuous decoding across USB boundaries");
}

static void CheckStorage()
{
    var services = Playlist.Parse("11B", """
    #EXTM3U
    #EXTINF:-1 sid="0x1af0",Łódź, wiadomości
    http://localhost/mp3/0x1af0
    #EXTINF:-1 sid="../invalid",Ignore
    #EXTINF:-1 sid="0x0301",Radio
    """);
    Check(services.Count == 2 && services[0].Label == "Łódź, wiadomości", "welle-cli playlist");
    Check(Programme.Channels.Count == 38 && Programme.Channels.Last() == "13F", "Band III");
    var folder = Directory.CreateTempSubdirectory();
    try
    {
        var store = new FilePresets(folder.FullName);
        var dab = store.Load(true);
        var fm = store.Load(false);
        dab[9] = services[0];
        fm[19] = new Fm(1080);
        store.Save(dab);
        store.Save(fm);
        Check(store.Load(true)[9] == services[0] && store.Load(false)[19] == new Fm(1080), "Independent banks");
        dab[9] = null;
        store.Save(dab);
        Check(store.Load(true)[9] == null, "Remove favorite");


        File.WriteAllLines(Path.Combine(folder.FullName, "dab.jsonl"), ["{", System.Text.Json.JsonSerializer.Serialize(services[1])]);
        var recovered = store.Load(true);
        Check(recovered[0] == null && recovered[1] == services[1], "Damaged preset preserves slot numbers");
        var settings = new RadioSettings { SampleRate = 912_000, OutputDevice = "External DAC", FmTenths = 1017, ReceiverLocation = new Coordinates(51, 19) };
        store.SaveSettings(settings);
        var restored = store.LoadSettings();
        Check(restored.ReceiverLocation == settings.ReceiverLocation, "Receiver location persists");
        Check(restored.SampleRate == 912_000 && restored.OutputDevice == "External DAC" && restored.FmTenths == 1017,
            "Audio and last-station settings persist");
    }

    finally { folder.Delete(true); }
}

static async Task CheckAac()
{
    var folder = Directory.CreateTempSubdirectory();
    try
    {
        string path = Path.Combine(folder.FullName, "audio.aac");
        var factory = new FFmpegAudio();
        await using (var writer = factory.OpenRecorder(path))
        {
            var silence = new byte[3840];
            for (int i = 0; i < 50; i++)
            {
                await writer.Write(silence, default);
            }
        }
        var probe = new System.Diagnostics.ProcessStartInfo("ffprobe")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            ArgumentList = { "-v", "error", "-show_streams", path }
        };
        using var child = System.Diagnostics.Process.Start(probe)!;
        string data = await child.StandardOutput.ReadToEndAsync();
        await child.WaitForExitAsync();
        Check(child.ExitCode == 0 && data.Contains("codec_name=aac") && data.Contains("sample_rate=48000")
            && data.Contains("channels=2"), "AAC stereo verified by ffprobe");
    }

    finally { folder.Delete(true); }
}

static async Task CheckAudioSession()
{
    var station = new Programme("11B", "0x1af0", "Test");
    var audio = new TestAudio();
    var session = new RadioSession(new TestTuner(), audio) { Volume = 0, RecordingPath = "test.aac" };
    try
    {
        await session.Play(station, new Progress<Reception>(), default);
    }

    catch (IOException ex) when (ex.Message == "Receiver stopped producing audio.") { }
    Check(audio.Monitor.Bytes.SequenceEqual(new byte[4]) && audio.Recording.Bytes.SequenceEqual(new byte[] { 1, 2, 3, 4 }),
        "Recording independent of muted monitor");
    Check(audio.Monitor.Closed && audio.Recording.Closed && session.RecordingPath == null, "Finalize after disconnect");


    session.Volume = 200;
    Check(session.Volume == 100, "Volume constrained to the dial range");
}


static async Task CheckRetuneKeepsAudioOutput()
{
    var tuner = new RetuneTuner();
    var audio = new TestAudio();
    var session = new RadioSession(tuner, audio);
    var changes = Channel.CreateUnbounded<Station>();
    using var stop = new CancellationTokenSource();
    Task playback = session.Play(new Fm(995), changes.Reader, new Progress<Reception>(), stop.Token);
    changes.Writer.TryWrite(new Fm(1017));
    await tuner.SecondStationStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));
    stop.Cancel();
    try { await playback; }
    catch (OperationCanceledException) { }
    Check(audio.PlayerOpens == 1, "Retune reuses the active audio output");
    Check(tuner.Stations.SequenceEqual(new[] { new Fm(995), new Fm(1017) }), "Retune starts the requested FM frequency");
}

sealed class TestTuner : ITuner
{
    public int InputRate { get; set; } = 1_140_000;
    public Task<IReadOnlyList<Programme>> Scan(string channel, CancellationToken token) =>
        throw new NotSupportedException();

    public async IAsyncEnumerable<ReadOnlyMemory<byte>> Receive(Station station, IProgress<Reception> display,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
    {
        await Task.Yield();
        yield return new byte[] { 1, 2, 3, 4 };
    }
}

sealed class TestAudio : IAudioFactory
{
    public string OutputDevice { get; set; } = "";
    public int PlayerOpens { get; private set; }
    public TestSink Monitor { get; } = new();
    public TestSink Recording { get; } = new();
    public IAudioSink OpenPlayer() { PlayerOpens++; return Monitor; }
    public IAudioSink OpenRecorder(string path) => Recording;
}

sealed class TestSink : IAudioSink
{
    public byte[] Bytes { get; private set; } = [];
    public bool Closed { get; private set; }
    public ValueTask Write(ReadOnlyMemory<byte> pcm, CancellationToken token)
    {
        Bytes = pcm.ToArray();
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        Closed = true;
        return ValueTask.CompletedTask;
    }
}

sealed class RetuneTuner : ITuner
{
    public int InputRate { get; set; } = 1_140_000;
    public List<Station> Stations { get; } = [];
    public TaskCompletionSource SecondStationStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task<IReadOnlyList<Programme>> Scan(string channel, CancellationToken token) => throw new NotSupportedException();

    public async IAsyncEnumerable<ReadOnlyMemory<byte>> Receive(Station station, IProgress<Reception> display,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
    {
        Stations.Add(station);
        if (Stations.Count == 2) SecondStationStarted.TrySetResult();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            yield return new byte[4];
            await Task.Delay(1, token);
        }
    }
}

sealed class IncompleteRegister : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        string body = request.RequestUri!.AbsolutePath.EndsWith(".csv")
            ? "Status;Program\n"
            : "<a href=\"/download/uke/pozwolenie_ukf_r_2027-01-01.csv\">";
        return Task.FromResult(new HttpResponseMessage { Content = new StringContent(body) });
    }
}
