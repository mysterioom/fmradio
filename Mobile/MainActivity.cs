using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using System.Net;
using System.Net.Sockets;

namespace Radio.Mobile;

[Activity(Label = "FM Radio", MainLauncher = true, Exported = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.KeyboardHidden)]
public sealed partial class MainActivity : Activity
{
    private const int DriverRequest = 43;
    private const int FmRate = 1_140_000;
    private const int DabRate = 2_048_000;
    private ISharedPreferences preferences = null!;
    private CancellationTokenSource? active;
    private bool pending;
    private int port;
    private volatile int frequency;
    private volatile int volume;
    private bool digital;
    private int channel;
    private DabStream? dab;
    private string Block => Programme.Channels[channel];

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        preferences = GetPreferences(FileCreationMode.Private)!;
        frequency = Math.Clamp(preferences.GetInt("fm", 995), Fm.Minimum, Fm.Maximum);
        channel = Math.Clamp(preferences.GetInt("block", 0), 0, Programme.Channels.Count - 1);
        digital = preferences.GetBoolean("digital", false);
        volume = Math.Clamp(preferences.GetInt("volume", 45), 0, 100);
        BuildScreen();
        Refresh();
    }

    private void Connect()
    {
        if (active != null)
        {
            StopRadio();
            return;
        }
        if (pending) return;
        // A random loopback port avoids taking over another SDR client's session.
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
        }
        int rate = digital ? DabRate : FmRate;
        var uri = Android.Net.Uri.Parse($"iqsrc://-a 127.0.0.1 -p {port} -s {rate}");
        using var request = new Intent(Intent.ActionView, uri);
        request.SetPackage("marto.rtl_tcp_andro");
        try
        {
            pending = true;
            Refresh();
            StartActivityForResult(request, DriverRequest);
        }
        catch (ActivityNotFoundException)
        {
            pending = false;
            Refresh();
            new AlertDialog.Builder(this)!.SetTitle("SDR Driver required")!
                .SetMessage("Install SDR Driver, connect an RTL-SDR via USB OTG and press Play again.")!
                .SetPositiveButton("Get driver", (_, _) => OpenDriverPage())!
                .SetNegativeButton("Cancel", (_, _) => { })!.Show();
        }
    }

    private void OpenDriverPage()
    {
        const string url = "https://play.google.com/store/apps/details?id=marto.rtl_tcp_andro";
        try { StartActivity(new Intent(Intent.ActionView, Android.Net.Uri.Parse(url))); }
        catch (ActivityNotFoundException) { message.Text = url; }
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != DriverRequest) return;
        pending = false;
        if (resultCode != Result.Ok)
        {
            Refresh();
            message.Text = data?.GetStringExtra("detailed_exception_message") ?? "USB access cancelled.";
            return;
        }
        _ = Listen();
    }

    private async Task Listen()
    {
        using var job = new CancellationTokenSource();
        active = job;
        Refresh();
        Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
        var decoder = digital ? new DabStream(Path.Combine(ApplicationInfo!.NativeLibraryDir!, "libfm_dab.so")) : null;
        dab = decoder;
        string? error = null;

        void Post(Action change) => RunOnUiThread(() =>
        {
            if (job == active && !job.IsCancellationRequested) change();
        });

        try
        {
            await Task.Run(async () =>
            {
                using var speaker = new Speaker(() => volume);
                if (decoder != null)
                {
                    decoder.Receive(Block, port, speaker,
                        (id, label) => Post(() => AddService(id, label)),
                        label => Post(() => message.Text = label), job.Token);
                    return;
                }
                await FmStream.Receive(port, FmRate, () => frequency,
                    (pcm, length) => speaker.Play(pcm, length, 48000),
                    (tuned, rds, stereo) =>
                    {
                        // Snapshot metadata on the DSP thread before the next block mutates it.
                        var snapshot = (rds.Name, rds.Text, rds.Status, stereo);
                        Post(() =>
                        {
                            if (tuned != frequency) return;
                            station.Text = snapshot.Name.Length > 0 ? snapshot.Name : "FM Radio";
                            message.Text = snapshot.Text;
                            status.Text = (snapshot.stereo ? "STEREO   " : "MONO   ") + snapshot.Status;
                        });
                    }, job.Token);
            });
        }
        catch (Exception ex) when (job.IsCancellationRequested)
        {
            Android.Util.Log.Debug("FMRadio", ex.Message);
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error("FMRadio", ex.ToString());
            error = "Reception stopped. Check the tuner and antenna. " + ex.Message;
        }
        finally
        {
            active = null;
            dab = null;
            if (!IsDestroyed)
            {
                Window?.ClearFlags(WindowManagerFlags.KeepScreenOn);
                Refresh();
                if (error != null) message.Text = error;
            }
        }
    }

    private void StopRadio()
    {
        if (active == null) return;
        play.Enabled = false;
        active.Cancel();
    }

    protected override void OnStop()
    {
        // This preview is foreground-only. Never leave the USB device held in the background.
        StopRadio();
        base.OnStop();
    }
}
