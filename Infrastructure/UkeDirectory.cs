using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Radio.Application;

namespace Radio.Infrastructure;

public sealed class UkeDirectory(string directory, HttpClient? client = null) : ITransmitterDirectory
{
    private const string Index = "https://bip.uke.gov.pl/pozwolenia-radiowe/wykaz-pozwolen-radiowych-tresci/stacje-radiofoniczne,4.html";
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        MaxResponseContentBufferSize = 5_000_000,
        Timeout = TimeSpan.FromSeconds(25)
    };
    private static readonly DateOnly SeedDate = new(2026, 12, 13);

    private SqliteConnection Open()
    {
        Directory.CreateDirectory(directory);
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(directory, "uke.db"), Pooling = false
        }.ToString());
        db.Open();
        using var schema = db.CreateCommand();
        schema.CommandText = """
            CREATE TABLE IF NOT EXISTS permits (frequency INTEGER, site TEXT);
            CREATE INDEX IF NOT EXISTS tuning ON permits(frequency);
            CREATE TABLE IF NOT EXISTS source (published TEXT, retrieved TEXT);
            """;
        schema.ExecuteNonQuery();
        return db;
    }

    public TransmitterSnapshot Find(Fm frequency)
    {
        using var db = Open();
        using var seed = typeof(UkeDirectory).Assembly.GetManifestResourceStream("uke.csv")!;
        Import(db, seed, SeedDate, new DateOnly(2026, 12, 30), CancellationToken.None);

        using var command = db.CreateCommand();
        command.CommandText = """
            SELECT published, retrieved FROM source;
            SELECT site FROM permits WHERE frequency = $fm;
            """;
        command.Parameters.AddWithValue("$fm", frequency.Tenths);
        using var reader = command.ExecuteReader();
        reader.Read();
        var published = DateOnly.Parse(reader.GetString(0), CultureInfo.InvariantCulture);
        var retrieved = DateOnly.Parse(reader.GetString(1), CultureInfo.InvariantCulture);
        reader.NextResult();
        var sites = new List<Transmitter>();
        while (reader.Read()) sites.Add(JsonSerializer.Deserialize<Transmitter>(reader.GetString(0))!);
        return new TransmitterSnapshot(published, retrieved, sites);
    }

    public async Task Update(CancellationToken token)
    {
        var http = client ?? Http;
        string page = await http.GetStringAsync(Index, token).ConfigureAwait(false);
        // Only the latest-decision register (R) is useful. H contains superseded permits.
        var link = Regex.Match(page,
            @"href=""(/download/[a-z0-9_/.-]+/pozwoleni[ae]_ukf_r_([0-9]{4}-[0-9]{2}-[0-9]{2})\.csv)""",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        if (!link.Success) throw new InvalidDataException("UKE FM register link unavailable.");
        var date = DateOnly.ParseExact(link.Groups[2].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var url = new Uri(new Uri(Index), link.Groups[1].Value);
        byte[] csv = await http.GetByteArrayAsync(url, token).ConfigureAwait(false);
        using var stream = new MemoryStream(csv);
        using var db = Open();
        Import(db, stream, date, DateOnly.FromDateTime(DateTime.UtcNow), token);
    }

    private static void Import(SqliteConnection db, Stream csv, DateOnly published, DateOnly retrieved,
        CancellationToken token)
    {
        // Readers keep the last good edition if downloading or parsing an update fails.
        using var transaction = db.BeginTransaction();
        using var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT 1 FROM source WHERE published >= $date";
        command.Parameters.AddWithValue("$date", published);
        if (command.ExecuteScalar() != null) return;

        command.CommandText = "DELETE FROM permits; DELETE FROM source; INSERT INTO source VALUES ($date, $today)";
        command.Parameters.AddWithValue("$today", retrieved);
        command.ExecuteNonQuery();
        command.Parameters.Clear();
        command.CommandText = "INSERT INTO permits VALUES ($frequency, $site)";
        var frequency = command.Parameters.Add("$frequency", SqliteType.Integer);
        var site = command.Parameters.Add("$site", SqliteType.Text);
        int count = 0;
        foreach (var row in UkePermits.Read(csv))
        {
            token.ThrowIfCancellationRequested();
            frequency.Value = row.Frequency;
            site.Value = JsonSerializer.Serialize(row.Site);
            command.ExecuteNonQuery();
            count++;
        }
        // Reject a truncated response even if it ended on a complete CSV record.
        if (count < 1000) throw new InvalidDataException("Incomplete UKE FM register.");
        transaction.Commit();
    }
}
