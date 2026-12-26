namespace Radio;

public abstract record Station;
public sealed record Fm : Station
{
    public int Tenths { get; }
    public Fm(int tenths) => Tenths = tenths is >= 875 and <= 1080
        ? tenths : throw new ArgumentOutOfRangeException(nameof(tenths));
    public override string ToString() => $"{Tenths / 10m:F1}";
}

public sealed record Programme : Station
{
    public static readonly IReadOnlyList<string> Channels = Array.AsReadOnly(
        (from number in Enumerable.Range(5, 9)
         from suffix in number == 13 ? "ABCDEF" : "ABCD"
         select $"{number}{suffix}").ToArray());

    public string Channel { get; }
    public string Id { get; }
    public string Label { get; }

    public Programme(string channel, string id, string label)
    {
        if (!Channels.Contains(channel)) throw new ArgumentException("Invalid Band III channel");
        if (id is not { Length: >= 6 and <= 10 } || !id.StartsWith("0x") || !id.Skip(2).All(Uri.IsHexDigit))
            throw new ArgumentException("Invalid DAB service ID");
        Channel = channel;
        Id = id;
        Label = string.IsNullOrWhiteSpace(label) ? id : label.Trim();
    }
    public override string ToString() => $"{Channel}  ·  {Label}";
}

public sealed class Presets
{
    readonly Station?[] slots;
    public Presets(bool digital) => slots = new Station?[digital ? 10 : 20];
    public int Count => slots.Length;
    public Station? this[int index]
    {
        get => slots[index];
        set
        {
            if (value != null && (value is Programme) != (Count == 10))
                throw new ArgumentException("Wrong band");
            slots[index] = value;
        }
    }
}
