using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Poe2BuildSync.Crafting;

internal sealed record SpendLine(string Material, int Quantity);
internal sealed record Attempt(Guid Id, long Revision, string? Proposed, string? Confirmation, SpendLine[] Lines)
{
    public PriceStamp? Stamp { get; init; }
    internal string Summary => string.Join(" · ", Lines.Select(l => $"{l.Quantity} × {l.Material}"));
}

internal sealed partial class ProjectStore
{
    internal Attempt[] History(Guid profile, Guid project)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT a.id,o.revision,a.proposed,a.confirmed,s.material,sum(s.quantity),p.snapshot
            FROM Attempts a JOIN Observations o ON o.id=a.observed
            LEFT JOIN RecordedPrices p ON p.attempt=a.id
            LEFT JOIN Spend s ON a.id=s.attempt
            WHERE a.profile=$profile AND a.project=$project
            GROUP BY a.id,s.material ORDER BY o.revision DESC
            """;
        cmd.Parameters.AddWithValue("$profile", profile.ToString());
        cmd.Parameters.AddWithValue("$project", project.ToString());
        using var reader = cmd.ExecuteReader();
        var rows = new List<(Guid Id, long Revision, string? Proposal, string? Status, SpendLine? Line)>();
        var stamps = new Dictionary<Guid,PriceStamp?>();
        while (reader.Read())
        {
            if (!reader.IsDBNull(6)) stamps[reader.GetGuid(0)] = JsonSerializer.Deserialize<PriceStamp>(reader.GetString(6));
            rows.Add((reader.GetGuid(0), reader.GetInt64(1), reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(5) || reader.GetInt32(5) == 0 ? null : new(reader.GetString(4), reader.GetInt32(5))));
        }
        return rows.GroupBy(r => r.Id).Select(g => new Attempt(g.Key, g.First().Revision, g.First().Proposal,
            g.First().Status, g.Select(r => r.Line).OfType<SpendLine>().ToArray()) { Stamp = stamps.GetValueOrDefault(g.Key) }).ToArray();
    }

    // The confirmation token is a compare-and-swap guard against retries and stale corrections.
    internal bool Record(Guid profile, Guid project, Guid attempt, string? token, SpendLine[] lines, string? league = null)
    {
        if (lines.Any(l => string.IsNullOrWhiteSpace(l.Material) || l.Material.Length > 90 || l.Quantity is < 1 or > 9999))
            throw new InvalidDataException("Choose a material and a positive quantity up to 9999.");
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            UPDATE Attempts SET confirmed=$new WHERE profile=$profile AND project=$project
            AND id=$id AND confirmed IS $old
            """;
        cmd.Parameters.AddWithValue("$profile", profile.ToString());
        cmd.Parameters.AddWithValue("$project", project.ToString());
        cmd.Parameters.AddWithValue("$id", attempt.ToString());
        cmd.Parameters.AddWithValue("$old", (object?)token ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$new", Guid.NewGuid().ToString());
        if (cmd.ExecuteNonQuery() != 1) return false;
        cmd.Parameters.AddWithValue("$date", DateTimeOffset.UtcNow.ToString("O"));
        if (token != null)
        {
            cmd.CommandText = """
                INSERT INTO Spend SELECT attempt,material,-sum(quantity),$date FROM Spend
                WHERE attempt=$id GROUP BY material HAVING sum(quantity)<>0
                """;
            cmd.ExecuteNonQuery();
        }
        foreach (var line in lines)
        {
            cmd.CommandText = "INSERT INTO Spend VALUES($id,$material,$quantity,$date)";
            cmd.Parameters.AddWithValue("$material", line.Material.Trim());
            cmd.Parameters.AddWithValue("$quantity", line.Quantity);
            cmd.ExecuteNonQuery();
            cmd.Parameters.RemoveAt("$material");
            cmd.Parameters.RemoveAt("$quantity");
        }
        if (token != null)
        {
            cmd.CommandText = "SELECT snapshot FROM RecordedPrices WHERE attempt=$id";
            if (cmd.ExecuteScalar() is string previous)
                league = JsonSerializer.Deserialize<PriceStamp>(previous)?.League ?? league;
        }
        if (league == null)
        {
            cmd.CommandText = "SELECT details FROM Projects WHERE id=$project AND profile=$profile";
            league = JsonSerializer.Deserialize<CraftDetails>((string)cmd.ExecuteScalar()!)!.Lab.League;
        }
        cmd.CommandText = token == null ? "SELECT digest FROM ExchangeHours ORDER BY hour DESC LIMIT 1" :
            "SELECT digest FROM ExchangeHours WHERE hour=(SELECT json_extract(snapshot,'$.Hour') FROM RecordedPrices WHERE attempt=$id)";
        var prices = cmd.ExecuteScalar() is string json ? JsonSerializer.Deserialize<ExchangeHour>(json) : null;
        if (token == null && prices?.Current != true) prices = null;
        var totals = new Dictionary<string,decimal>();
        foreach (var unit in ExchangeHour.Units)
            if (Quote.Price(lines, prices, league, unit).Total is decimal total) totals[unit] = total;
        cmd.CommandText = "INSERT OR REPLACE INTO RecordedPrices VALUES($id,$stamp)";
        cmd.Parameters.AddWithValue("$stamp", JsonSerializer.Serialize(new PriceStamp(prices?.Hour ?? 0, league, totals)));
        cmd.ExecuteNonQuery();
        tx.Commit();
        return true;
    }
}
