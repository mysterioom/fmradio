using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Radio.Mobile;

internal static class MobileReceiverTest
{
    public static async Task Run()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        int frequency = 995;
        int blocks = 0;
        var client = FmStream.Receive(((IPEndPoint)server.LocalEndpoint).Port, 1_140_000,
            () => frequency, (_, length) =>
            {
                if (length <= 0 || length % 2 != 0) throw new Exception("Invalid stereo block.");
                if (++blocks == 1) frequency = 1017;
                else stop.Cancel();
            }, (_, _, _) => { }, stop.Token);

        using var connection = await server.AcceptTcpClientAsync(timeout.Token);
        using var pipe = connection.GetStream();
        await pipe.WriteAsync("RTL0"u8.ToArray(), timeout.Token);
        await pipe.WriteAsync(new byte[8], timeout.Token);
        await Expect(2, 1_140_000);
        await Expect(3, 0);
        byte[] samples = new byte[7 * 32768];
        Array.Fill(samples, (byte)127);
        await Expect(1, 99_500_000);
        await pipe.WriteAsync(samples, timeout.Token);
        await Expect(1, 101_700_000);
        await pipe.WriteAsync(samples, timeout.Token);
        await Expect(0x7e, 0);
        try { await client; }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        if (blocks != 2) throw new Exception("Missing mobile PCM after retune.");
        Console.WriteLine("PASS Android SDR Driver handshake, stereo PCM, live retune and USB release");

        async Task Expect(byte command, int value)
        {
            var packet = new byte[5];
            await pipe.ReadExactlyAsync(packet, timeout.Token);
            if (packet[0] != command || BinaryPrimitives.ReadInt32BigEndian(packet.AsSpan(1)) != value)
                throw new Exception($"Unexpected rtl_tcp command, expected {command} = {value}.");
        }
    }
}
