using System.Buffers.Binary;
using System.Text;

namespace Radio.Mobile;

internal sealed class DabStream(string executable)
{
    private Stream? control;

    public void Select(uint id)
    {
        var input = control;
        if (input == null) return;
        input.Write(Encoding.ASCII.GetBytes($"{id}\n"));
        input.Flush();
    }

    public void Receive(string channel, int port, Speaker speaker, Action<uint, string> service,
        Action<string> text, CancellationToken token)
    {
        using var builder = new Java.Lang.ProcessBuilder(executable, channel, port.ToString());
        builder.RedirectError(new Java.IO.File("/dev/null"));
        using var process = builder.Start() ?? throw new IOException("DAB decoder failed to start.");
        using var stop = token.Register(process.Destroy);
        try
        {
            using var output = process.InputStream!;
            using var input = process.OutputStream!;
            control = input;
            byte[] header = new byte[12];
            byte[] payload = new byte[131072];
            short[] samples = new short[payload.Length / 2];
            while (!token.IsCancellationRequested)
            {
                output.ReadExactly(header);
                int type = BinaryPrimitives.ReadInt32LittleEndian(header);
                uint value = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4));
                int size = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(8));
                if (size < 0 || size > payload.Length) throw new IOException("Invalid DAB packet.");
                output.ReadExactly(payload, 0, size);
                switch (type)
                {
                    case 1:
                        service(value, Encoding.UTF8.GetString(payload, 0, size).Trim());
                        break;
                    case 2 when value is >= 8000 and <= 96000 && size % 4 == 0:
                        Buffer.BlockCopy(payload, 0, samples, 0, size);
                        speaker.Play(samples, size / 2, (int)value);
                        break;
                    case 3:
                        text(Encoding.UTF8.GetString(payload, 0, size));
                        break;
                    default:
                        throw new IOException("Unknown DAB packet format.");
                }
            }
        }
        finally
        {
            control = null;
            process.Destroy();
        }
    }
}
