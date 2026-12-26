using Radio.Application;
using System.Text.Json;

namespace Radio.Infrastructure;

public sealed class FilePresets(string directory) : IPresetStore
{
    string FileName(Presets bank) => Path.Combine(directory, bank.Count == 10 ? "dab.jsonl" : "stations.txt");

    public Presets Load(bool digital)
    {
        var bank = new Presets(digital);
        var path = FileName(bank);
        if (!File.Exists(path)) return bank;
        int i = 0;
        foreach (var line in File.ReadLines(path).Take(bank.Count))
        {
            try
            {
                if (digital) bank[i] = JsonSerializer.Deserialize<Programme>(line);
                else if (int.TryParse(line, out int n) && n is >= 875 and <= 1080) bank[i] = new Fm(n);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException) { /* Skip malformed slot. */ }
            i++;
        }
        return bank;
    }

    public void Save(Presets bank)
    {
        Directory.CreateDirectory(directory);
        var path = FileName(bank);
        File.WriteAllLines(path + ".tmp", Enumerable.Range(0, bank.Count).Select(i =>
            bank.Count == 10 ? JsonSerializer.Serialize(bank[i] as Programme) : ((bank[i] as Fm)?.Tenths ?? 0).ToString()));
        File.Move(path + ".tmp", path, true);
    }
}
