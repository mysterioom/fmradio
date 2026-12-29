using Avalonia.Interactivity;
using System.Globalization;
using Avalonia.Input;

namespace Radio.Desktop;

public sealed partial class Dashboard
{
    private bool muted;

    private void ConfigureAudioControls()
    {
        VolumeSlider.Value = session.Volume;
        VolumeSlider.ValueChanged += (_, _) => UpdateVolume(false);
        MuteKey.Click += (_, _) => UpdateVolume(!muted);
        UpdateVolume(false);

        PreviousKey.Click += (_, _) => Tune(-1);
        NextKey.Click += (_, _) => Tune(1);
        Frequency.GotFocus += (_, _) => Frequency.SelectAll();
        Frequency.LostFocus += (_, _) => CommitFrequency();
        // Handle arrows before the text editor consumes them for caret navigation.
        Frequency.AddHandler(KeyDownEvent, OnFrequencyKey, RoutingStrategies.Tunnel);
        ChannelPicker.ItemsSource = Programme.Channels;
        ChannelPicker.SelectionChanged += (_, _) =>
        {
            int index = ChannelPicker.SelectedIndex;
            if (digital && active == null && index >= 0 && index != channelIndex)
            {
                SelectChannel(index);
            }
        };
    }

    private void UpdateVolume(bool mute)
    {
        // Keep the slider at the user's listening level so unmute restores it.
        muted = mute;
        session.Volume = mute ? 0 : (int)Math.Round(VolumeSlider.Value);
        VolumeLabel.Text = mute ? "MUTED" : $"{session.Volume}%";
        MuteKey.Content = mute ? "UNMUTE" : "MUTE";
        MuteKey.Classes.Set("active", mute);
    }

    private void OnFrequencyKey(object? sender, KeyEventArgs args)
    {
        switch (args.Key)
        {
            case Key.Enter:
                CommitFrequency();
                break;
            case Key.Escape:
                RefreshTuning();
                break;
            case Key.Up:
            case Key.Down:
                Tune(args.Key == Key.Up ? 1 : -1);
                break;
            default:
                return;
        }

        Frequency.SelectAll();
        args.Handled = true;
    }

    private void CommitFrequency()
    {
        if (digital || Recording) return;

        // Both decimal separators are common on European keyboards.
        string input = Frequency.Text?.Trim().Replace(',', '.') ?? "";
        if (decimal.TryParse(input, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var mhz)
            && mhz >= Fm.Minimum / 10m && mhz <= Fm.Maximum / 10m && mhz * 10 == decimal.Truncate(mhz * 10))
        {
            SetFrequency((int)(mhz * 10));
        }
        else
        {
            Message.Text = "Use 87.5–108.0 MHz in 0.1 MHz steps";
        }
        RefreshTuning();
    }

    private void RefreshTuning()
    {
        bool enabled = active == null || (!digital && !Recording);
        Frequency.IsVisible = !digital;
        ChannelPicker.IsVisible = digital;
        Frequency.IsEnabled = ChannelPicker.IsEnabled = enabled;
        Frequency.Text = new Fm(frequency).ToString();
        ChannelPicker.SelectedIndex = channelIndex;
        TuningLabel.Text = digital ? "DAB CHANNEL" : "FREQUENCY  ·  MHz";
        PreviousKey.IsEnabled = enabled && (digital ? channelIndex > 0 : frequency > Fm.Minimum);
        NextKey.IsEnabled = enabled && (digital ? channelIndex < Programme.Channels.Count - 1 : frequency < Fm.Maximum);
    }
}
