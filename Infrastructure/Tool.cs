using System.Diagnostics;

namespace Radio.Infrastructure;

/// <summary>Owns a single native child process and drains its diagnostic pipe.</summary>
internal sealed class Tool : IDisposable
{
    private readonly Process process = new();
    private volatile string? lastError;

    public Stream Output => process.StandardOutput.BaseStream;
    public Stream Input => process.StandardInput.BaseStream;

    public Tool(string name, bool sink, string? audioDevice, params string[] arguments)
    {
        string binary = OperatingSystem.IsWindows() ? name + ".exe" : name;
        string local = Path.Combine(AppContext.BaseDirectory, binary);
        process.StartInfo = new ProcessStartInfo(File.Exists(local) ? local : name)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = sink,
            RedirectStandardOutput = !sink,
            RedirectStandardError = true
        };

        // ArgumentList preserves spaces and native quoting rules without a shell.
        foreach (var argument in arguments)
        {
            process.StartInfo.ArgumentList.Add(argument);
        }
        if (name == "ffplay" && !string.IsNullOrWhiteSpace(audioDevice))
        {
            // SDL2 uses this variable to select an exact playback device by name.
            process.StartInfo.Environment["SDL_AUDIO_DEVICE_NAME"] = audioDevice;
        }

        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
            {
                lastError = e.Data;
                FileLog.Error($"{process.StartInfo.FileName}: {e.Data}");
            }
        };

        try
        {
            process.Start();
            FileLog.Info($"Started {name} process (PID {process.Id}).");
            process.BeginErrorReadLine();
            if (name == "welle-cli")
            {
                // The server sends audio over HTTP. Drain stdout to prevent a blocked writer.
                process.BeginOutputReadLine();
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Check()
    {
        if (process.HasExited)
        {
            string message = lastError ?? $"{process.StartInfo.FileName} exited ({process.ExitCode}).";
            FileLog.Error(message);
            throw new IOException(message);
        }
    }

    public async Task Finish()
    {
        Input.Close();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException error)
        {
            throw new IOException("Timed out finalizing audio.", error);
        }

        if (process.ExitCode != 0)
        {
            Check();
        }
    }

    public void Kill()
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
        }
        catch (InvalidOperationException)
        {
            // The process may exit between checking its state and calling Kill.
        }
    }

    public void Dispose()
    {
        Kill();
        try
        {
            process.WaitForExit(2000);
        }
        catch (InvalidOperationException)
        {
            // Start failed before the OS assigned a process handle.
        }
        finally
        {
            try
            {
                FileLog.Info($"Process {process.StartInfo.FileName} exited with code {process.ExitCode}.");
            }
            catch (InvalidOperationException)
            {
                FileLog.Info($"Process {process.StartInfo.FileName} did not start.");
            }
            process.Dispose();
        }
    }
}
