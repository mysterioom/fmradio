using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using Radio.Application;

namespace Radio.Infrastructure;

public sealed class RtlTuner : ITuner
{
    public Task<IReadOnlyList<Programme>> Scan(string channel, CancellationToken token) =>
        Multiplex.Discover(channel, null, token);

    public async IAsyncEnumerable<ReadOnlyMemory<byte>> Receive(Station station, IProgress<Reception> display,
        [EnumeratorCancellation] CancellationToken token)
    {
        if (station is Programme service)
        {
            using var mux = new Multiplex(service.Channel);
            await mux.WaitFor(service.Id, token);
            using var decode = new Tool("ffmpeg", false, "-nostdin", "-v", "error", "-rw_timeout", "8000000",
                "-i", mux.StreamUrl(service.Id), "-f", "s16le", "-ar", "48000", "-ac", "2", "pipe:1");
            using var cancel = token.Register(decode.Kill);
            var samples = new byte[3840];
            display.Report(new(service.Label, service.Channel, $"DAB+    {service.Id}", "", false));
            while (true)
            {
                await decode.Output.ReadExactlyAsync(samples, token);
                yield return samples;
            }
        }

        var fm = (Fm)station;
        using var rtl = new Tool("rtl_sdr", false, "-f", (fm.Tenths * 100000).ToString(), "-s", "1140000", "-b", "32768", "-");
        using var stop = token.Register(rtl.Kill);
        var receiver = new Receiver();
        byte[] iq = new byte[32768], bytes = new byte[2800];
        short[] pcm = new short[1400];
        int frame = 0;
        while (true)
        {
            await rtl.Output.ReadExactlyAsync(iq, token);
            int length = receiver.Process(iq, pcm) * 2;
            Buffer.BlockCopy(pcm, 0, bytes, 0, length);
            if (frame++ % 20 == 0)
            {
                var s = receiver.Station;
                display.Report(new(s.Name, s.Text, s.Status, s.Details, receiver.Stereo));
            }
            yield return bytes.AsMemory(0, length);
        }
    }
}

// One welle-cli instance owns the tuner for exactly one channel.
internal sealed class Multiplex : IDisposable
{
    readonly Tool server;
    readonly string channel;
    readonly HttpClient http = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
    { Timeout = TimeSpan.FromSeconds(1), MaxResponseContentBufferSize = 128000 };

    public Multiplex(string channel)
    {
        this.channel = channel;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        http.BaseAddress = new Uri($"http://127.0.0.1:{port}/");
        server = new Tool("welle-cli", false, "-F", "rtl_sdr", "-c", channel, "-w", port.ToString());
    }

    public string StreamUrl(string id) => $"{http.BaseAddress}mp3/{id}";

    public static async Task<IReadOnlyList<Programme>> Discover(string channel, string? id, CancellationToken token)
    {
        using var mux = new Multiplex(channel);
        return await mux.WaitFor(id, token);
    }

    public async Task<IReadOnlyList<Programme>> WaitFor(string? id, CancellationToken token)
    {
        bool responded = false;
        IReadOnlyList<Programme> found = [];
        for (int attempt = 0; attempt < (id == null ? 16 : 32); attempt++)
        {
            await Task.Delay(350, token);
            server.Check();
            try
            {
                var list = await http.GetStringAsync("mux.m3u", token);
                responded = true;
                found = Playlist.Parse(channel, list);
                if (found.Any(s => s.Id == id)) return found;
            }
            catch (HttpRequestException) { }
            catch (TaskCanceledException) when (!token.IsCancellationRequested) { }
        }
        if (!responded) throw new IOException("welle-cli did not serve mux.m3u.");
        if (id != null) throw new IOException($"No signal for {id} on {channel}.");
        return found;
    }

    public void Dispose() { http.Dispose(); server.Dispose(); }
}

public static class Playlist
{
    public static IReadOnlyList<Programme> Parse(string channel, string text)
    {
        var services = new Dictionary<string, Programme>();
        foreach (var line in text.Split('\n'))
        {
            const string prefix = "#EXTINF:-1 sid=\"";
            int end = line.IndexOf("\",", StringComparison.Ordinal);
            if (!line.StartsWith(prefix, StringComparison.Ordinal) || end <= prefix.Length) continue;
            var id = line[prefix.Length..end];
            try { services[id] = new Programme(channel, id, line[(end + 2)..]); }
            catch (ArgumentException) { /* Ignore malformed service identifiers. */ }
        }
        return services.Values.ToArray();
    }
}
