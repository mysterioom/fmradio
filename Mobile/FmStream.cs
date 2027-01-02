using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace Radio.Mobile;

/// <summary>One rtl_tcp connection per listening session. Retuning keeps the device open.</summary>
internal static class FmStream
{
    public static async Task Receive(int port, int rate, Func<int> target,
        Action<short[], int> play, Action<int, Rds, bool> display, CancellationToken token)
    {
        using var client = new TcpClient { NoDelay = true };
        await client.ConnectAsync(IPAddress.Loopback, port, token);
        using var stream = client.GetStream();
        var header = new byte[12];
        await stream.ReadExactlyAsync(header, token);
        if (!header.AsSpan(0, 4).SequenceEqual("RTL0"u8))
            throw new IOException("The USB driver did not return an RTL-SDR stream.");

        await Command(stream, 2, rate, token);
        await Command(stream, 3, 0, token); // Automatic tuner gain.
        byte[] iq = new byte[32768];
        short[] pcm = new short[2048];
        int tuned = 0;
        Receiver? receiver = null;
        long nextReport = 0;
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                int requested = target();
                if (requested != tuned)
                {
                    tuned = new Fm(requested).Tenths;
                    await Command(stream, 1, tuned * 100_000, token);
                    // Discard buffered data before starting a fresh stereo and RDS lock.
                    for (int i = 0; i < 6; i++) await stream.ReadExactlyAsync(iq, token);
                    receiver = new Receiver(rate);
                    nextReport = 0;
                }
                await stream.ReadExactlyAsync(iq, token);
                int count = receiver!.Process(iq, pcm);
                play(pcm, count);
                if (Environment.TickCount64 >= nextReport)
                {
                    display(tuned, receiver.Station, receiver.Stereo);
                    nextReport = Environment.TickCount64 + 300;
                }
            }
        }
        finally
        {
            // The Android driver also supports an explicit device release command.
            try { await Command(stream, 0x7e, 0, CancellationToken.None); }
            catch (IOException) { }
        }
    }

    private static ValueTask Command(Stream stream, byte command, int value, CancellationToken token)
    {
        var packet = new byte[5];
        packet[0] = command;
        BinaryPrimitives.WriteInt32BigEndian(packet.AsSpan(1), value);
        return stream.WriteAsync(packet, token);
    }
}
