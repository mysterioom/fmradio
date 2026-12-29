using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Radio.Application;
using Radio.Infrastructure;
using Serilog;

namespace Radio.Desktop;

public sealed class RadioApp : Avalonia.Application
{
    [STAThread]
    public static void Main(string[] args)
    {
        ConfigureLogging();
        Log.Information("Starting {ApplicationName}.", "FM Radio");

        try
        {
            AppBuilder.Configure<RadioApp>()
                .UsePlatformDetect()
                .StartWithClassicDesktopLifetime(args);
        }
        catch (Exception error)
        {
            Log.Fatal(error, "The application terminated unexpectedly.");
            throw;
        }
        finally
        {
            Log.Information("FM Radio stopped.");
            Log.CloseAndFlush();
        }
    }

    private static void ConfigureLogging()
    {
        string logPath = FileLog.LogPath;
        string? directory = Path.GetDirectoryName(logPath);
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .Enrich.FromLogContext()
            .WriteTo.Console(
                outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
            .WriteTo.File(
                logPath,
                rollingInterval: RollingInterval.Day,
                fileSizeLimitBytes: 1_048_576,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: 4,
                shared: true,
                outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} {Level:u3}] {Message:lj}{NewLine}{Exception}")
            .CreateLogger();
    }

    public override void Initialize()
    {
        Name = "FM Radio";
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
    }

    internal static RadioSession CreateSession() => new(new RtlTuner(), new FFmpegAudio());

    internal static IPresetStore CreateStore()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new FilePresets(Path.Combine(root, "FMRadio"));
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new Dashboard();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
