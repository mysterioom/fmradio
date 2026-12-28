using System.Globalization;

sealed class Dashboard : Form
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new Dashboard());
    }

    private readonly Color amber = Color.FromArgb(255, 185, 83), panel = Color.FromArgb(34, 41, 49);
    private readonly int[] memory = new int[20];
    private readonly Button[] keys = new Button[20];
    private readonly string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FMRadio", "stations.txt");
    private readonly System.Windows.Forms.Timer refresh = new() { Interval = 300 };
    private readonly NumericUpDown dial = new() { Minimum = 87.5m, Maximum = 108, Increment = .1m, DecimalPlaces = 1, Value = 99.5m };
    private readonly TrackBar volume = new() { Maximum = 100, Value = 40, TickStyle = TickStyle.None };
    private readonly TextBox details = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    private readonly Label ps, rt, status, mode;
    private readonly Button power;
    Playback? playback;
    bool wanted, closing;
    int Channel => (int)(dial.Value * 10);

    T Place<T>(T item, int x, int y, int width, int height, float size) where T : Control
    {
        item.Font = new Font("Segoe UI", size);
        item.Bounds = new Rectangle(x, y, width, height);
        item.ForeColor = ForeColor;
        item.BackColor = BackColor;
        Controls.Add(item);
        return item;
    }

    Label Caption(string text, int x, int y, int w, int h, float size) =>
        Place(new Label { Text = text, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, AutoEllipsis = true }, x, y, w, h, size);
    Button Key(string text, int x, int y, int w, Action action)
    {
        var key = Place(new Button { Text = text, FlatStyle = FlatStyle.Flat }, x, y, w, 42, 10);
        key.BackColor = panel;
        key.FlatAppearance.BorderSize = 0;
        key.Click += (_, _) => action();
        return key;
    }

    Dashboard()
    {
        Text = "FM Radio";
        BackColor = Color.FromArgb(17, 22, 28);
        ForeColor = Color.WhiteSmoke;
        ClientSize = new Size(680, 538);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        Caption("FM   /   01      •      RTL-SDR", 24, 12, 370, 28, 10).ForeColor = amber;
        mode = Caption("OFF", 510, 12, 146, 28, 10);
        mode.TextAlign = ContentAlignment.MiddleRight;
        Place(dial, 24, 57, 168, 60, 29).ForeColor = amber;
        Caption("MHz", 202, 71, 55, 36, 13);
        ps = Caption("", 275, 46, 375, 70, 26);
        rt = Caption("", 24, 120, 632, 62, 13);
        status = Caption("", 24, 184, 632, 33, 10);
        status.ForeColor = amber;
        power = Key("PLAY", 24, 232, 100, Toggle);
        Key("−", 132, 232, 54, () => dial.DownButton());
        Key("+", 194, 232, 54, () => dial.UpButton());
        Caption("VOL", 272, 232, 48, 42, 10);
        Place(volume, 320, 237, 182, 40, 10);
        Key("RDS  /  INFO", 516, 232, 140, () => ClientSize = new Size(680, ClientSize.Height == 538 ? 730 : 538));
        Caption("PRESETS     /     Click to tune    ·    Right-click to save    ·    Shift + right-click to clear", 24, 285, 640, 34, 10);
        Place(details, 24, 538, 632, 172, 10);
        try
        {
            if (File.Exists(file))
            {
                int j = 0;
                foreach (string line in File.ReadLines(file).Take(20))
                {
                    if (int.TryParse(line, out int c) && c is >= 875 and <= 1080)
                    {
                        memory[j] = c;
                    }
                    j++;
                }
            }
        }
        catch (Exception ex) { status.Text = ex.Message; }
        for (int i = 0; i < 20; i++)
        {
            int k = i;
            keys[k] = Key("", 24 + 128 * (i % 5), 323 + 49 * (i / 5), 120, () =>
            {
                if (memory[k] != 0)
                {
                    dial.Value = memory[k] / 10m;
                }
            });
            keys[k].MouseUp += (_, e) =>
            {
                if (e.Button != MouseButtons.Right)
                {
                    return;
                }
                int old = memory[k];
                memory[k] = (ModifierKeys & Keys.Shift) != 0 ? 0 : Channel;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    File.WriteAllLines(file + ".tmp", memory.Select(n => n.ToString(CultureInfo.InvariantCulture)));
                    File.Move(file + ".tmp", file, true);
                }
                catch (Exception ex) { memory[k] = old; MessageBox.Show(ex.Message); }
                PaintKeys();
            };
        }
        PaintKeys();
        dial.ValueChanged += (_, _) =>
        {
            PaintKeys();
            playback?.Cancel();
        };
        volume.ValueChanged += (_, _) => { if (playback != null) playback.Volume = volume.Value / 100f; };
        refresh.Tick += (_, _) =>
        {
            if (playback == null)
            {
                return;
            }
            var s = playback.Snapshot();
            ps.Text = s.Name;
            rt.Text = s.Text;
            status.Text = s.Status;
            details.Text = s.Info;
            mode.Text = s.Stereo ? "STEREO" : "MONO";
        };
        FormClosing += (_, e) =>
        {
            if (playback == null)
            {
                return;
            }
            closing = true;
            wanted = false;
            e.Cancel = true;
            playback.Cancel();
        };
    }

    void PaintKeys()
    {
        for (int k = 0; k < 20; k++)
        {
            keys[k].Text = $"{k + 1:00}    " + (memory[k] == 0 ? "—" : (memory[k] / 10m).ToString("F1"));
            keys[k].ForeColor = memory[k] == Channel ? amber : ForeColor;
        }
    }

    async void Toggle()
    {
        if (playback != null)
        {
            wanted = false;
            playback.Cancel();
            return;
        }
        wanted = true;
        power.Text = "STOP";
        while (wanted)
        {
            using var current = new Playback();
            playback = current;
            refresh.Start();
            try
            {
                await current.Run(Channel, volume.Value / 100f);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { wanted = false; MessageBox.Show(ex.Message, "FM Radio"); }
            finally { refresh.Stop(); playback = null; }
        }
        mode.Text = "OFF";
        power.Text = "PLAY";
        ps.Text = rt.Text = status.Text = details.Text = "";
        if (closing)
        {
            Close();
        }
    }
}
