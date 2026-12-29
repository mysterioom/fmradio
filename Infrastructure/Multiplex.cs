using System.Net;
using System.Net.Sockets;

namespace Radio.Infrastructure;

// One welle-cli instance owns the tuner for exactly one channel.
internal sealed class Multiplex : IDisposable
{
    private readonly Tool server;
    private readonly string channel;
    private readonly HttpClient http = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(1),
        MaxResponseContentBufferSize = 128000
    };

    public Multiplex(string channel)
    {
        this.channel = channel;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        http.BaseAddress = new Uri($"http://127.0.0.1:{port}/");
        server = new Tool("welle-cli", false, null, "-F", "rtl_sdr", "-c", channel, "-w", port.ToString());
    }

    public string StreamUrl(string id) => $"{http.BaseAddress}mp3/{id}";

    public static async Task<IReadOnlyList<Programme>> Discover(string channel, CancellationToken token)
    {
        using var mux = new Multiplex(channel);
        return await mux.WaitFor(null, token);
    }

    public async Task<IReadOnlyList<Programme>> WaitFor(string? id, CancellationToken token)
    {
        bool responded = false;
        IReadOnlyList<Programme> found = [];
        // Discovery needs the full dwell time to collect late service labels.
        // When recalling a favorite, start as soon as its service appears.
        int attempts = id == null ? 16 : 32;
        for (int attempt = 0; attempt < attempts; attempt++)
        {
            await Task.Delay(350, token);
            server.Check();
            try
            {
                var list = await http.GetStringAsync("mux.m3u", token);
                responded = true;
                found = Playlist.Parse(channel, list);
                if (found.Any(s => s.Id == id))
                {
                    return found;
                }
            }
            catch (HttpRequestException) { }
            catch (TaskCanceledException) when (!token.IsCancellationRequested) { }
        }
        if (!responded)
        {
            throw new IOException("welle-cli did not serve mux.m3u.");
        }
        if (id != null)
        {
            throw new IOException($"No signal for {id} on {channel}.");
        }
        return found;
    }

    public void Dispose()
    {
        http.Dispose();
        server.Dispose();
    }
}
