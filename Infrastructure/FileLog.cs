using System.Text;

namespace Radio.Infrastructure;

/// <summary>Small dependency-free application log with bounded disk usage.</summary>
public static class FileLog
{
    private const long MaximumBytes = 1_048_576;
    private static readonly object Gate = new();
    private static readonly string PathName = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FMRadio", "logs", "fmradio.log");

    public static string LogPath => PathName;

    public static void Info(string message) => Write("INFO", message, null);
    public static void Error(string message, Exception? error = null) => Write("ERROR", message, error);

    private static void Write(string level, string message, Exception? error)
    {
        lock (Gate)
        {
            try
            {
                string? directory = Path.GetDirectoryName(PathName);
                if (directory is null)
                    return;
                Directory.CreateDirectory(directory);

                var info = new FileInfo(PathName);
                if (info.Exists && info.Length >= MaximumBytes)
                {
                    string previous = PathName + ".1";
                    File.Move(PathName, previous, overwrite: true);
                }

                string entry = $"{DateTimeOffset.Now:O} [{level}] {message}";
                if (error is not null)
                {
                    entry += Environment.NewLine + error;
                }

                File.AppendAllText(PathName, entry + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception writeError) when (writeError is IOException or UnauthorizedAccessException)
            {
                // Logging must never stop radio playback when storage is unavailable.
            }
        }
    }
}
