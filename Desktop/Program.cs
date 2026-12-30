using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform;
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
        if (OperatingSystem.IsMacOS())
        {
            var settings = CreateSettingsItem();
            settings.Gesture = new KeyGesture(Key.OemComma, KeyModifiers.Meta);
            NativeMenu.SetMenu(this, new NativeMenu { settings });

            using var icon = AssetLoader.Open(new Uri("avares://FMRadio/Radio.png"));
            var tray = new TrayIcon
            {
                Icon = new WindowIcon(icon),
                ToolTipText = Name,
                Menu = new NativeMenu { CreateSettingsItem() },
                IsVisible = true
            };
            TrayIcon.SetIcons(this, new TrayIcons { tray });
        }
    }

    private NativeMenuItem CreateSettingsItem()
    {
        var item = new NativeMenuItem("Settings…");
        item.Click += async (_, _) =>
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: Dashboard window })
            {
                if (window.WindowState == WindowState.Minimized)
                {
                    window.WindowState = WindowState.Normal;
                }
                window.Activate();
                await window.ShowSettings();
            }
        };
        return item;
    }

    internal static RadioSession CreateSession() => new(new RtlTuner(), new FFmpegAudio());

    private static string DataFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FMRadio");

    internal static IPresetStore CreateStore() => new FilePresets(DataFolder);
    internal static ITransmitterDirectory CreateDirectory() => new UkeDirectory(DataFolder);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new Dashboard();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
