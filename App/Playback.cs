using NAudio.Wave;
using System.Diagnostics;
using Radio;

sealed class Playback : IDisposable
{
    private readonly CancellationTokenSource stop = new();
    private readonly Receiver receiver = new();
    private readonly WaveOutEvent output = new() { DesiredLatency = 120 };
    private readonly BufferedWaveProvider buffer = new(new WaveFormat(48000, 16, 2))
    {
        BufferDuration = TimeSpan.FromMilliseconds(500),
        DiscardOnBufferOverflow = true
    };
    private readonly VolumeWaveProvider16 gain;
    public Playback() => gain = new(buffer);
    public float Volume
    {
        set => gain.Volume = value;
    }

    public (string Name, string Text, string Status, string Info, bool Stereo) Snapshot()
    {
        lock (receiver)
        {
            var s = receiver.Station;
            return (s.Name, s.Text, s.Status, s.Details, receiver.Stereo);
        }
    }

    public async Task Run(int channel, float volume)
    {
        string exe = Path.Combine(AppContext.BaseDirectory, "rtl_sdr.exe");
        if (!File.Exists(exe))
        {
            throw new FileNotFoundException("Place rtl_sdr.exe and its DLLs beside FMRadio.exe.");
        }
        using var source = new Process
        {
            StartInfo = new(exe, $"-f {channel * 100000} -s 1140000 -b 32768 -")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            }
        };
        string? error = null;
        source.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) error = e.Data; };
        output.Init(gain);
        Volume = volume;
        source.Start();
        try
        {
            using var registration = stop.Token.Register(() =>
            {
                try
                {
                    if (!source.HasExited)
                    {
                        source.Kill();
                    }
                }
                catch (InvalidOperationException) { }
            });
            source.BeginErrorReadLine();
            await Task.Run(async () =>
            {
                var iq = new byte[32768];
                var pcm = new short[1400];
                var bytes = new byte[2800];
                var stream = source.StandardOutput.BaseStream;
                while (true)
                {
                    await stream.ReadExactlyAsync(iq, stop.Token);
                    int length;
                    lock (receiver)
                    {
                        length = 2 * receiver.Process(iq, pcm);
                    }
                    Buffer.BlockCopy(pcm, 0, bytes, 0, length);
                    buffer.AddSamples(bytes, 0, length);
                    if (output.PlaybackState == PlaybackState.Stopped && buffer.BufferedBytes >= 19000)
                    {
                        output.Play();
                    }
                }
            });
        }
        catch (IOException) when (stop.IsCancellationRequested) { }
        catch (EndOfStreamException) { throw new IOException(error ?? "RTL-SDR disconnected."); }
        finally
        {
            if (!source.HasExited)
            {
                source.Kill();
            }
            await source.WaitForExitAsync();
        }
    }

    public void Cancel() => stop.Cancel();
    public void Dispose()
    {
        output.Dispose();
        stop.Dispose();
    }
}
