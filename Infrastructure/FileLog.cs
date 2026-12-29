using Serilog;

namespace Radio.Infrastructure;

/// <summary>Application logging facade shared by the UI and infrastructure adapters.</summary>
public static class FileLog
{
    public static string LogPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FMRadio", "logs", "fmradio.log");

    public static void Info(string message) => Log.Information("{Message}", message);

    public static void Error(string message, Exception? error = null)
    {
        if (error is null)
        {
            Log.Error("{Message}", message);
            return;
        }

        Log.Error(error, "{Message}", message);
    }
}
