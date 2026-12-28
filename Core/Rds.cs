namespace Radio;

public sealed class Rds
{
    // EN 50067 basic character set, bytes 80..FF
    private const string Extended =
        "áàéèíìóòúùÑÇŞβ¡Ĳ" + "âäêëîïôöûüñçşğıĳ" +
        "ªα©‰Ğěňőπ€£$←↑→↓" + "º¹²³±İńűµ¿÷°¼½¾§" +
        "ÁÀÉÈÍÌÓÒÚÙŘČŠŽĐĿ" + "ÂÄÊËÎÏÔÖÛÜřčšžđŀ" +
        "ÃÅÆŒŷÝÕØÞŊŔĆŚŹŤð" + "ãåæœŵýõøþŋŕćśźťħ";

    private const int TrafficProgramme = 0x400;
    private const int TrafficAnnouncement = 0x10;
    private const int Music = 0x08;
    private readonly char[] serviceName = new char[8];
    private readonly char[] radioText = new char[64];
    private readonly char[] programmeTypeName = new char[8];
    private readonly SortedSet<int> frequencies = [];
    private readonly string?[] latestGroups = new string?[32];

    private int programmeId = -1;
    private int programmeType;
    private int flags;
    private int decoderInfo;
    private int textMode = -1;
    private int typeNameFlag = -1;
    private int tagGroup = -1;
    private string clock = "";
    private string network = "";
    private string countryCode = "";

    public int Count { get; private set; }
    public string Tags { get; private set; } = "";
    public string Name => ReadText(serviceName);
    public string Text => ReadText(radioText);

    public string Status => programmeId < 0
        ? "Searching for RDS…"
        : $"PI {programmeId:X4}    PTY {programmeType:D2}    TP {Indicator(TrafficProgramme)}    " +
          $"TA {Indicator(TrafficAnnouncement)}    AF {frequencies.Count}    {clock}";

    public string Details
    {
        get
        {
            string alternatives = string.Join(", ", frequencies.Select(value => (value / 10.0).ToString("F1")));
            string audio = (flags & Music) != 0 ? "Music" : "Speech";
            return $"PTYN {ReadText(programmeTypeName)}   {countryCode}   {network}\r\n" +
                   $"RT+ {Tags}\r\nAF MHz   {alternatives}\r\n" +
                   $"DI {decoderInfo:X}    M/S {audio}    Groups {Count}\r\n" +
                   string.Join("\r\n", latestGroups.Where(group => group != null));
        }
    }

    /// <summary>Consume a complete group after its four checkwords have been verified.</summary>
    public void Accept(int a, int b, int c, int d)
    {
        if (programmeId != a)
        {
            ResetStation(a);
        }

        Count++;
        // Block B starts with a four-bit group number and one version bit.
        int group = b >> 11;
        char version = (group & 1) == 0 ? 'A' : 'B';
        latestGroups[group] = $"{group / 2}{version}   {a:X4} {b:X4} {c:X4} {d:X4}";
        programmeType = (b >> 5) & 31;
        flags = (flags & ~TrafficProgramme) | (b & TrafficProgramme);

        if (group == tagGroup)
        {
            ReadTags(b, c, d);
        }

        switch (group)
        {
            case 0 or 1: // 0A / 0B
                ReadService(b, c, d);
                break;
            case 2 when (c & 0x7000) == 0: // 1A, variant 0
                countryCode = $"ECC {c & 255:X2}";
                break;
            case 4 or 5: // 2A / 2B
                ReadRadioText(b, c, d);
                break;
            case 6 when d == 0x4BD7: // 3A announces the group carrying RadioText Plus.
                tagGroup = b & 31;
                break;
            case 8: // 4A
                ReadClock(b, c, d);
                break;
            case 20: // 10A
                ReadTypeName(b, c, d);
                break;
            case 28 or 29: // 14A / 14B
                network = $"EON PI {d:X4} TP {(b >> 4) & 1}";
                break;
            case 31: // 15B
                flags = (flags & ~TrafficAnnouncement) | (b & TrafficAnnouncement);
                break;
        }
    }

    private void ResetStation(int id)
    {
        programmeId = id;
        flags = decoderInfo = 0;
        textMode = typeNameFlag = tagGroup = -1;
        clock = network = countryCode = Tags = "";
        Array.Clear(serviceName);
        Array.Clear(radioText);
        Array.Clear(programmeTypeName);
        Array.Clear(latestGroups);
        frequencies.Clear();
    }

    private void ReadService(int b, int c, int d)
    {
        int segment = b & 3;
        WritePair(serviceName, segment * 2, d);
        flags = (flags & TrafficProgramme) | (b & (TrafficAnnouncement | Music));

        // Each segment carries one of the four decoder identification bits.
        int mask = 8 >> segment;
        decoderInfo = (decoderInfo & ~mask) | ((b & 4) != 0 ? mask : 0);
        if ((b & 0x800) == 0)
        {
            AddFrequency(c >> 8);
            AddFrequency(c & 255);
        }
    }

    private void AddFrequency(int code)
    {
        if (code is >= 1 and <= 204)
        {
            frequencies.Add(Fm.Minimum + code);
        }
    }

    private void ReadRadioText(int b, int c, int d)
    {
        // A version change or an A/B toggle starts a new message. Keep the
        // original character positions intact because RT+ tags refer to offsets.
        int mode = b & 0x810;
        if (mode != textMode)
        {
            Array.Clear(radioText);
            Tags = "";
            textMode = mode;
        }

        bool versionA = (b & 0x800) == 0;
        int offset = (b & 15) * (versionA ? 4 : 2);
        if (versionA)
        {
            WritePair(radioText, offset, c);
            offset += 2;
        }
        WritePair(radioText, offset, d);
    }

    private void ReadTags(int b, int c, int d)
    {
        if ((b & 8) == 0)
        {
            Tags = "";
            return;
        }

        // Two packed descriptors, each with a content type, start and length minus one.
        string first = Tag(((b & 7) << 3) | (c >> 13), (c >> 7) & 63, ((c >> 1) & 63) + 1);
        string second = Tag(((c & 1) << 5) | (d >> 11), (d >> 5) & 63, (d & 31) + 1);
        Tags = first + second;
    }

    private string Tag(int type, int start, int length)
    {
        if (type == 0 || start + length > radioText.Length)
        {
            return "";
        }

        var value = radioText.AsSpan(start, length);
        if (value.ContainsAny('\0', '\r'))
        {
            return "";
        }

        string label = type switch
        {
            1 => "Title",
            2 => "Album",
            4 => "Artist",
            _ => $"Tag {type}"
        };
        return $"{label} {value}  ";
    }

    private void ReadTypeName(int b, int c, int d)
    {
        if (typeNameFlag != (b & 16))
        {
            Array.Clear(programmeTypeName);
            typeNameFlag = b & 16;
        }

        int offset = (b & 1) * 4;
        WritePair(programmeTypeName, offset, c);
        WritePair(programmeTypeName, offset + 2, d);
    }

    private void ReadClock(int b, int c, int d)
    {
        // Modified Julian Date is followed by UTC and a signed half-hour offset.
        int day = ((b & 3) << 15) | (c >> 1);
        int hour = ((c & 1) << 4) | (d >> 12);
        int minute = (d >> 6) & 63;
        int offset = (d & 31) * ((d & 32) == 0 ? 30 : -30);
        if (hour < 24 && minute < 60)
        {
            clock = new DateTime(1858, 11, 17).AddDays(day)
                .AddHours(hour).AddMinutes(minute + offset).ToString("yyyy-MM-dd HH:mm");
        }
    }

    private string Indicator(int bit) => (flags & bit) != 0 ? "●" : "○";

    private static string ReadText(char[] buffer)
    {
        int end = Array.IndexOf(buffer, '\r');
        return new string(buffer, 0, end < 0 ? buffer.Length : end).Replace('\0', ' ').Trim();
    }

    private static void WritePair(char[] destination, int offset, int word)
    {
        destination[offset] = Decode(word >> 8);
        destination[offset + 1] = Decode(word & 255);
    }

    private static char Decode(int value) => value switch
    {
        >= 128 => Extended[value - 128],
        13 => '\r',
        < 32 or 127 => ' ',
        36 => '¤',
        94 => '―',
        96 => '‖',
        126 => '¯',
        _ => (char)value
    };
}
