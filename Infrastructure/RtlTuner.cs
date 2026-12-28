using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Radio.Application;

namespace Radio.Infrastructure;

public sealed class RtlTuner : ITuner
{
    private const int UsbBlockBytes = 32_768;

    public Task<IReadOnlyList<Programme>> Scan(string channel, CancellationToken token) =>
        Multiplex.Discover(channel, token);

    public IAsyncEnumerable<ReadOnlyMemory<byte>> Receive(
        Station station, IProgress<Reception> display, CancellationToken token) => station switch
        {
            Programme service => ReceiveDigital(service, display, token),
            Fm frequency => ReceiveFm(frequency, display, token),
            _ => throw new ArgumentException("Unsupported station type.", nameof(station))
        };

    private static async IAsyncEnumerable<ReadOnlyMemory<byte>> ReceiveDigital(
        Programme service, IProgress<Reception> display, [EnumeratorCancellation] CancellationToken token)
    {
        using var multiplex = new Multiplex(service.Channel);
        await multiplex.WaitFor(service.Id, token);
        using var decoder = new Tool("ffmpeg", false,
            "-nostdin", "-v", "error", "-rw_timeout", "8000000", "-i", multiplex.StreamUrl(service.Id),
            "-f", "s16le", "-ar", "48000", "-ac", "2", "pipe:1");
        using var stop = token.Register(decoder.Kill);

        var samples = new byte[3840]; // 20 ms of 48 kHz stereo
        display.Report(new Reception(service.Label, service.Channel, $"DAB+    {service.Id}", "", false));
        while (true)
        {
            await decoder.Output.ReadExactlyAsync(samples, token);
            yield return samples;
        }
    }

    private static async IAsyncEnumerable<ReadOnlyMemory<byte>> ReceiveFm(
        Fm frequency, IProgress<Reception> display, [EnumeratorCancellation] CancellationToken token)
    {
        using var rtl = new Tool("rtl_sdr", false, "-f", (frequency.Tenths * 100_000).ToString(),
            "-s", Receiver.InputRate.ToString(), "-b", UsbBlockBytes.ToString(), "-");
        using var stop = token.Register(rtl.Kill);
        var receiver = new Receiver();
        var iq = new byte[UsbBlockBytes];

        // Demodulate straight into the borrowed output block. All supported desktop
        // targets are little-endian, matching FFmpeg's s16le input format.
        int maxFrames = (int)Math.Ceiling(UsbBlockBytes / 2d * 48_000 / Receiver.InputRate);
        var pcm = new byte[maxFrames * 2 * sizeof(short)];
        int frame = 0;
        while (true)
        {
            await rtl.Output.ReadExactlyAsync(iq, token);
            int samples = receiver.Process(iq, MemoryMarshal.Cast<byte, short>(pcm.AsSpan()));

            // Metadata only needs a few updates per second, independently of USB throughput.
            if (frame++ % 20 == 0)
            {
                var station = receiver.Station;
                display.Report(new Reception(station.Name, station.Text, station.Status,
                    station.Details, receiver.Stereo));
            }

            yield return pcm.AsMemory(0, samples * sizeof(short));
        }
    }
}
