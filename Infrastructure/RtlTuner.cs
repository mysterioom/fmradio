using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Radio.Application;

namespace Radio.Infrastructure;

public sealed class RtlTuner : ITuner
{
    private const int UsbBlockBytes = 32_768;
    public int InputRate { get; set; } = 1_140_000;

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

    private async IAsyncEnumerable<ReadOnlyMemory<byte>> ReceiveFm(
        Fm frequency, IProgress<Reception> display, [EnumeratorCancellation] CancellationToken token)
    {
        using var rtl = new Tool("rtl_sdr", false, "-f", (frequency.Tenths * 100_000).ToString(),
            "-s", InputRate.ToString(), "-b", UsbBlockBytes.ToString(), "-");
        using var stop = token.Register(rtl.Kill);
        var receiver = new Receiver(InputRate);
        var iq = new byte[UsbBlockBytes];

        // Demodulate straight into the borrowed output block. All supported desktop
        // targets are little-endian, matching FFmpeg's s16le input format.
        int maxFrames = (int)Math.Ceiling(UsbBlockBytes / 2d * 48_000 / InputRate);
        var pcm = new byte[maxFrames * 2 * sizeof(short)];
        int frame = 0;
        while (true)
        {
            int received = await ReadBlock(rtl.Output, iq, token);
            if (received == 0)
            {
                token.ThrowIfCancellationRequested();
                const string message = "RTL-SDR disconnected while streaming. Check the USB connection and restart playback.";
                FileLog.Error(message);
                throw new IOException(message);
            }

            // A device can return a short final block when it disconnects. Process
            // complete I/Q pairs before reporting the disconnect on the next read.
            int usableBytes = received & ~1;
            if (usableBytes == 0)
            {
                continue;
            }

            int samples = receiver.Process(iq.AsSpan(0, usableBytes), MemoryMarshal.Cast<byte, short>(pcm.AsSpan()));

            // Metadata only needs a few updates per second, independently of USB throughput.
            if (frame++ % 20 == 0)
            {
                var station = receiver.Station;
                display.Report(new Reception(station.Name, station.Text, station.Status,
                    station.Details, receiver.Stereo, frequency.Tenths));
            }

            if (samples > 0)
            {
                yield return pcm.AsMemory(0, samples * sizeof(short));
            }
        }
    }

    private static async Task<int> ReadBlock(Stream source, byte[] buffer, CancellationToken token)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int read = await source.ReadAsync(buffer.AsMemory(total), token);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }
}
