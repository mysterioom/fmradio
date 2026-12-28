using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Radio.Desktop;

public sealed partial class Dashboard
{
    private const int KeysPerBank = 5;
    private readonly Button[] keys = new Button[KeysPerBank];
    private readonly TextBlock[] labels = new TextBlock[KeysPerBank];
    private readonly TextBlock[] numbers = new TextBlock[KeysPerBank];
    private Presets presets = new(false);
    private int page;
    private PresetAction action;

    private enum PresetAction
    {
        Recall,
        Save,
        Clear
    }

    private void CreatePresetKeys()
    {
        // The five physical keys stay mounted, even when changing bands or pages.
        for (int index = 0; index < keys.Length; index++)
        {
            int keyNumber = index;
            numbers[index] = new TextBlock
            {
                FontSize = 10,
                Opacity = .7,
                VerticalAlignment = VerticalAlignment.Center
            };
            labels[index] = new TextBlock
            {
                Width = 67,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            var key = new Button
            {
                Classes = { "memory" },
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children = { numbers[index], labels[index] }
                }
            };
            key.Click += (_, _) => UsePreset(page * KeysPerBank + keyNumber);
            Grid.SetColumn(key, index);
            Memory.Children.Add(key);
            keys[index] = key;
        }

        BankKey.Click += (_, _) =>
        {
            page = (page + 1) % (presets.Count / KeysPerBank);
            RefreshPresets();
        };

        SaveKey.Click += (_, _) => SetPresetAction(PresetAction.Save);
        ClearKey.Click += (_, _) => SetPresetAction(PresetAction.Clear);
    }

    private void LoadPresets()
    {
        page = 0;
        try
        {
            presets = store.Load(digital);
        }
        catch (Exception error)
        {
            presets = new Presets(digital);
            ShowError(error);
        }

        SetPresetAction(PresetAction.Recall);
    }

    private void SetPresetAction(PresetAction requested)
    {
        action = action == requested ? PresetAction.Recall : requested;
        SaveKey.Classes.Set("active", action == PresetAction.Save);
        ClearKey.Classes.Set("active", action == PresetAction.Clear);
        RefreshPresets();
    }

    private void RefreshPresets()
    {
        BankKey.Content = $"BANK  {page + 1}/{presets.Count / KeysPerBank}";
        var selected = Selected;
        for (int i = 0; i < keys.Length; i++)
        {
            int slot = page * KeysPerBank + i;
            var key = keys[i];
            var station = presets[slot];
            var label = station is Programme service ? service.Label : station?.ToString();
            numbers[i].Text = $"{slot + 1:00}";
            labels[i].Text = label ?? "—";
            ToolTip.SetTip(key, station?.ToString() ?? "Empty");
            key.Classes.Set("active", station != null && station == selected);
            key.IsEnabled = action != PresetAction.Recall || active == null || (!digital && !Recording && !scanning);
            key.Opacity = station == null && action == PresetAction.Recall ? .55 : 1;
        }
    }

    private void UsePreset(int slot)
    {
        if (action == PresetAction.Recall)
        {
            switch (presets[slot])
            {
                case Fm fm:
                    SetFrequency(fm.Tenths);
                    break;
                case Programme service:
                    SelectProgramme(service);
                    break;
                default:
                    return;
            }

            if (active == null)
            {
                Start();
            }
            return;
        }

        if (action == PresetAction.Save && Selected == null)
        {
            Message.Text = "Select a service first";
            return;
        }

        var previous = presets[slot];
        presets[slot] = action == PresetAction.Save ? Selected : null;
        try
        {
            store.Save(presets);
        }
        catch (Exception error)
        {
            presets[slot] = previous;
            ShowError(error);
        }

        SetPresetAction(PresetAction.Recall);
    }
}
