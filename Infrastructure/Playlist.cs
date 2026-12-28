namespace Radio.Infrastructure;

public static class Playlist
{
    public static IReadOnlyList<Programme> Parse(string channel, string text)
    {
        var services = new Dictionary<string, Programme>();
        foreach (var line in text.Split('\n'))
        {
            const string prefix = "#EXTINF:-1 sid=\"";
            int end = line.IndexOf("\",", StringComparison.Ordinal);
            if (!line.StartsWith(prefix, StringComparison.Ordinal) || end <= prefix.Length)
            {
                continue;
            }
            var id = line[prefix.Length..end];
            try
            {
                services[id] = new Programme(channel, id, line[(end + 2)..]);
            }
            catch (ArgumentException) { /* Ignore malformed service identifiers. */ }
        }
        return services.Values.ToArray();
    }
}
