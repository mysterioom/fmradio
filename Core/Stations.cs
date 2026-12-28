using System.Collections.ObjectModel;

namespace Radio;

public abstract record Station;

public sealed record Fm : Station
{
    public const int Minimum = 875;
    public const int Maximum = 1080;

    public int Tenths { get; }
    public Fm(int tenths) => Tenths = tenths is >= Minimum and <= Maximum
        ? tenths : throw new ArgumentOutOfRangeException(nameof(tenths));
    public override string ToString() => $"{Tenths / 10m:F1}";
}

public sealed record Programme : Station
{
    public static readonly ReadOnlyCollection<string> Channels = Array.AsReadOnly(
        (from number in Enumerable.Range(5, 9)
         from suffix in number == 13 ? "ABCDEF" : "ABCD"
         select $"{number}{suffix}").ToArray());

    public string Channel { get; }
    public string Id { get; }
    public string Label { get; }

    public Programme(string channel, string id, string label)
    {
        if (!Channels.Contains(channel))
        {
            throw new ArgumentException("Invalid Band III channel");
        }
        if (id is not { Length: >= 6 and <= 10 } || !id.StartsWith("0x") || !id.Skip(2).All(Uri.IsHexDigit))
        {
            throw new ArgumentException("Invalid DAB service ID");
        }
        Channel = channel;
        Id = id;
        Label = string.IsNullOrWhiteSpace(label) ? id : label.Trim();
    }

    public override string ToString() => $"{Channel}  ·  {Label}";
}

public sealed class Presets
{
    private readonly Station?[] slots;
    public bool Digital { get; }
    public Presets(bool digital)
    {
        Digital = digital;
        slots = new Station?[digital ? 10 : 20];
    }

    public int Count => slots.Length;
    public Station? this[int index]
    {
        get => slots[index];
        set
        {
            if (value != null && (value is Programme) != Digital)
            {
                throw new ArgumentException("Wrong band");
            }
            slots[index] = value;
        }
    }
}
