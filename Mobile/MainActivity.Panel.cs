using Android.App;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using System.Globalization;

namespace Radio.Mobile;

public sealed partial class MainActivity
{
    private static readonly Color Amber = Color.Rgb(255, 190, 100);
    private static readonly Color Panel = Color.Rgb(40, 45, 50);
    private TextView station = null!, message = null!, status = null!, tuning = null!, caption = null!;
    private Button fm = null!, dabBand = null!, play = null!, lower = null!, higher = null!;
    private LinearLayout choices = null!;
    private readonly Dictionary<uint, Button> services = [];

    private int Dp(int units) => (int)(units * Resources!.DisplayMetrics!.Density + 0.5f);

    private GradientDrawable Surface(Color color)
    {
        var background = new GradientDrawable();
        background.SetColor(color);
        background.SetCornerRadius(Dp(10));
        return background;
    }

    private LinearLayout Column() => new(this) { Orientation = Orientation.Vertical };

    private TextView Label(string text, int size, Color color)
    {
        var label = new TextView(this) { Text = text, TextSize = size };
        label.SetTextColor(color);
        label.SetPadding(Dp(6), Dp(5), Dp(6), Dp(5));
        return label;
    }

    private Button Key(string title, Action click)
    {
        var button = new Button(this) { Text = title, TextSize = 15, Background = Surface(Panel) };
        button.SetAllCaps(false);
        button.SetTextColor(Color.White);
        button.Click += (_, _) => click();
        return button;
    }

    private LinearLayout Row(params View[] items)
    {
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        foreach (var item in items)
        {
            var layout = new LinearLayout.LayoutParams(0, Dp(52), item == play ? 2 : 1);
            layout.SetMargins(Dp(3), Dp(4), Dp(3), Dp(4));
            row.AddView(item, layout);
        }
        return row;
    }

    private void BuildScreen()
    {
        var scroll = new ScrollView(this);
        scroll.SetFitsSystemWindows(true);
        scroll.SetBackgroundColor(Color.Rgb(21, 24, 27));
        var body = Column();
        body.SetPadding(Dp(14), Dp(24), Dp(14), Dp(40));
        body.AddView(Label("FM RADIO     /     RTL-SDR", 14, Color.LightGray));
        fm = Key("FM", () => SwitchBand(false));
        dabBand = Key("DAB+", () => SwitchBand(true));
        body.AddView(Row(fm, dabBand));

        var display = Column();
        display.Background = Surface(Color.Rgb(9, 12, 13));
        display.SetPadding(Dp(10), Dp(8), Dp(10), Dp(8));
        tuning = Label("", 38, Amber);
        tuning.Click += (_, _) => ChooseFrequency();
        station = Label("", 22, Amber);
        message = Label("", 16, Color.White);
        message.SetMinLines(2);
        status = Label("", 13, Amber);
        foreach (var label in new[] { tuning, station, message, status }) display.AddView(label);
        body.AddView(display);
        lower = Key("−", () => Step(-1));
        higher = Key("+", () => Step(1));
        play = Key("Play", Connect);
        body.AddView(Row(lower, play, higher));
        var volumeLabel = Label($"VOLUME    {volume}%", 13, Color.LightGray);
        body.AddView(volumeLabel);
        var slider = new SeekBar(this) { Max = 100, Progress = volume };
        slider.SetMinimumHeight(Dp(48));
        slider.ProgressChanged += (_, args) =>
        {
            volume = args.Progress;
            volumeLabel.Text = $"VOLUME    {volume}%";
        };
        slider.StopTrackingTouch += (_, _) => preferences.Edit()!.PutInt("volume", volume)!.Apply();
        body.AddView(slider);
        caption = Label("", 13, Color.LightGray);
        body.AddView(caption);
        choices = Column();
        body.AddView(choices);
        scroll.AddView(body);
        SetContentView(scroll);
    }

    private void SwitchBand(bool useDab)
    {
        digital = useDab;
        preferences.Edit()!.PutBoolean("digital", digital)!.Apply();
        Refresh();
    }

    private void Refresh()
    {
        bool idle = active == null && !pending;
        fm.Enabled = dabBand.Enabled = idle;
        fm.SetTextColor(digital ? Color.White : Amber);
        dabBand.SetTextColor(digital ? Amber : Color.White);
        play.Text = pending ? "USB…" : !idle ? "Stop" : digital ? "Scan" : "Play";
        play.Enabled = !pending;
        play.Background = Surface(Amber);
        play.SetTextColor(Color.Black);
        lower.Enabled = higher.Enabled = tuning.Enabled = idle || (!pending && !digital);
        tuning.Text = digital ? $"Block {Block}" : $"{new Fm(frequency)} MHz";
        station.Text = digital ? "DAB+" : "FM Radio";
        message.Text = pending ? "Allow USB access in SDR Driver." : idle
            ? "Tap the display to tune. Connect your USB receiver." : digital
                ? "Searching for services… Select one below." : "Tuning…";
        status.Text = digital ? "BAND III" : "87.5 – 108.0 MHz";
        caption.Text = digital ? "SERVICES" : "PRESETS    /    HOLD TO SAVE";
        services.Clear();
        choices.RemoveAllViews();
        if (!digital) RefreshPresets();
    }

    private Button Preset(int index)
    {
        string key = $"preset{index}";
        int saved = preferences.GetInt(key, 0);
        var button = Key(saved == 0 ? $"· {index + 1}" : new Fm(saved).ToString(), () =>
        {
            if (saved > 0) SetFrequency(saved);
            else message.Text = "Hold this button to save the tuned frequency.";
        });
        if (saved == frequency) button.SetTextColor(Amber);
        button.LongClick += (_, args) =>
        {
            args.Handled = true;
            preferences.Edit()!.PutInt(key, frequency)!.Apply();
            RefreshPresets();
        };
        return button;
    }

    private void RefreshPresets()
    {
        choices.RemoveAllViews();
        for (int i = 0; i < 20; i += 4)
            choices.AddView(Row(Preset(i), Preset(i + 1), Preset(i + 2), Preset(i + 3)));
    }

    private void Step(int delta)
    {
        if (digital) SetChannel(Math.Clamp(channel + delta, 0, Programme.Channels.Count - 1));
        else SetFrequency(Math.Clamp(frequency + delta, Fm.Minimum, Fm.Maximum));
    }

    private void SetFrequency(int value)
    {
        frequency = value;
        preferences.Edit()!.PutInt("fm", value)!.Apply();
        Refresh();
    }

    private void SetChannel(int index)
    {
        channel = index;
        preferences.Edit()!.PutInt("block", channel)!.Apply();
        Refresh();
    }

    private void ChooseFrequency()
    {
        var dialog = new AlertDialog.Builder(this);
        if (digital)
        {
            dialog.SetTitle("Band III channel")!
                .SetItems(Programme.Channels.ToArray(), (_, args) => SetChannel(args.Which))!.Show();
            return;
        }
        var input = new EditText(this)
        {
            InputType = Android.Text.InputTypes.ClassNumber | Android.Text.InputTypes.NumberFlagDecimal,
            Text = new Fm(frequency).ToString()
        };
        input.SelectAll();
        dialog.SetTitle("FM frequency · MHz")!.SetView(input)!
            .SetPositiveButton("Tune", (_, _) =>
            {
                if (decimal.TryParse(input.Text?.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture, out var value) && value is >= 87.5m and <= 108m
                    && value * 10 == decimal.Truncate(value * 10))
                    SetFrequency((int)(value * 10));
                else message.Text = "Enter 87.5–108.0 MHz in 0.1 MHz steps.";
            })!.SetNegativeButton("Cancel", (_, _) => { })!.Show();
    }

    private void AddService(uint id, string label)
    {
        if (!services.TryGetValue(id, out var button))
        {
            button = Key(label, () =>
            {
                try
                {
                    dab?.Select(id);
                    station.Text = services[id].Text;
                    message.Text = "";
                    foreach (var entry in services)
                        entry.Value.SetTextColor(entry.Key == id ? Amber : Color.White);
                }
                catch (Exception ex) { message.Text = ex.Message; }
            });
            services.Add(id, button);
            choices.AddView(Row(button));
            status.Text = $"BAND III    /    {services.Count} services";
        }
        button.Text = label;
    }
}
