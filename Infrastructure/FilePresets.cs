using System.Globalization;
using System.Text.Json;
using Radio.Application;

namespace Radio.Infrastructure;

public sealed class FilePresets(string directory) : IPresetStore, IRadioSettingsStore
{
    public Presets Load(bool digital)
    {
        var bank = new Presets(digital);
        string path = FileName(bank);
        if (!File.Exists(path))
        {
            return bank;
        }

        int index = 0;
        foreach (string line in File.ReadLines(path).Take(bank.Count))
        {
            // A damaged record must not shift all subsequent preset numbers.
            bank[index++] = digital ? ReadProgramme(line) : ReadFrequency(line);
        }

        return bank;
    }

    public void Save(Presets bank)
    {
        Directory.CreateDirectory(directory);
        string path = FileName(bank);
        string temp = path + ".tmp";
        File.WriteAllLines(temp, Enumerable.Range(0, bank.Count).Select(index => Format(bank, index)));
        File.Move(temp, path, overwrite: true);
    }

    public RadioSettings LoadSettings()
    {
        string path = Path.Combine(directory, "settings.json");
        if (!File.Exists(path)) return new RadioSettings();
        try
        {
            return JsonSerializer.Deserialize<RadioSettings>(File.ReadAllText(path)) ?? new RadioSettings();
        }
        catch (JsonException)
        {
            return new RadioSettings();
        }
    }

    public void SaveSettings(RadioSettings settings)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "settings.json");
        string temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, path, overwrite: true);
    }

    private string FileName(Presets bank) =>
        Path.Combine(directory, bank.Digital ? "dab.jsonl" : "stations.txt");

    private static string Format(Presets bank, int index) => bank.Digital
        ? JsonSerializer.Serialize(bank[index] as Programme)
        : ((bank[index] as Fm)?.Tenths ?? 0).ToString(CultureInfo.InvariantCulture);

    // Keep the original Windows file format: integer tenths of a MHz, zero for an empty slot.
    private static Fm? ReadFrequency(string line) =>
        int.TryParse(line, out int tenths) && tenths is >= Fm.Minimum and <= Fm.Maximum
            ? new Fm(tenths)
            : null;

    private static Programme? ReadProgramme(string line)
    {
        try
        {
            return JsonSerializer.Deserialize<Programme>(line);
        }
        catch (Exception error) when (error is JsonException or ArgumentException)
        {
            return null;
        }
    }
}
