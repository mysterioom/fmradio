using System.Diagnostics;
using Radio.Application;

namespace Radio.Infrastructure;

internal sealed class Tool : IDisposable
{
    readonly Process process = new();
    volatile string? lastError;
    public Stream Output => process.StandardOutput.BaseStream;
    public Stream Input => process.StandardInput.BaseStream;

    public Tool(string name, bool sink, params string[] arguments)
    {
        string local = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? name + ".exe" : name);
        process.StartInfo = new ProcessStartInfo(File.Exists(local) ? local : name)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = sink,
            RedirectStandardOutput = !sink,
            RedirectStandardError = true
        };
        foreach (var arg in arguments) process.StartInfo.ArgumentList.Add(arg);
        process.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) lastError = e.Data; };
        try
        {
            process.Start();
            process.BeginErrorReadLine();
            if (name == "welle-cli") process.BeginOutputReadLine();
        }
        catch { Dispose(); throw; }
    }

    public void Check()
    {
        if (process.HasExited) throw new IOException(lastError ?? $"{process.StartInfo.FileName} exited ({process.ExitCode}).");
    }

    public async Task Finish()
    {
        Input.Close();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { throw new IOException("Timed out finalizing audio."); }
        if (process.ExitCode != 0) Check();
    }

    public void Kill()
    {
        try { if (!process.HasExited) process.Kill(); }
        catch (InvalidOperationException) { }
    }

    public void Dispose()
    {
        Kill();
        try { process.WaitForExit(2000); }
        catch (InvalidOperationException) { }
        process.Dispose();
    }
}

public sealed class FFmpegAudio : IAudioFactory
{
    static readonly string[] Format = ["-v", "error", "-f", "s16le", "-ar", "48000", "-ch_layout", "stereo", "-i", "pipe:0"];
    public IAudioSink OpenPlayer() => new Sink(new Tool("ffplay", true,
        ["-nodisp", "-autoexit", "-probesize", "32", "-analyzeduration", "1", .. Format]), false);

    public IAudioSink OpenRecorder(string path) => new Sink(new Tool("ffmpeg", true,
        ["-n", .. Format, "-c:a", "aac", "-b:a", "192k", "-f", "adts", Path.GetFullPath(path)]), true);

    sealed class Sink(Tool tool, bool finalize) : IAudioSink
    {
        public async ValueTask Write(ReadOnlyMemory<byte> pcm, CancellationToken token)
        {
            tool.Check();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            using var registration = timeout.Token.Register(tool.Kill);
            await tool.Input.WriteAsync(pcm, timeout.Token);
        }

        public async ValueTask DisposeAsync()
        {
            try { if (finalize) await tool.Finish(); }
            finally { tool.Dispose(); }
        }
    }
}
