using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Radio.Desktop;

public sealed partial class Dashboard
{
    private async Task SelectService()
    {
        if (services.Count == 0)
        {
            Message.Text = "Use SCAN or AUTO to find services";
            return;
        }

        var list = new ListBox
        {
            ItemsSource = services,
            SelectedItem = programme,
            MaxHeight = 270
        };

        if (await Confirm("DAB+ services", list) && list.SelectedItem is Programme selected)
        {
            SelectProgramme(selected);
        }
    }

    private void SelectProgramme(Programme selected)
    {
        programme = selected;
        channelIndex = Programme.Channels.IndexOf(selected.Channel);
        RefreshDisplay();
    }

    private Task<bool> Confirm(string title, Control content)
    {
        var confirm = new Button { Content = "Select", IsDefault = true };
        var dialog = new Window
        {
            Title = title,
            Width = 310,
            CanResize = false,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(14),
                Spacing = 12,
                Children = { content, confirm }
            }
        };

        confirm.Click += (_, _) => dialog.Close(true);
        return dialog.ShowDialog<bool>(this);
    }

    private void ShowDetails()
    {
        new Window
        {
            Title = "RDS",
            Width = 520,
            Height = 350,
            Content = new TextBox
            {
                Text = reception?.Details ?? "Waiting for RDS…",
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap
            }
        }.Show(this);
    }
}
