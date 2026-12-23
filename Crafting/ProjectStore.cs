using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace Poe2BuildSync.Crafting;

internal sealed record CraftProject(Guid Id, Guid Profile, string Name, Target Target, long Revision = 0)
{
    public CraftDetails Details { get; init; } = new();
}

internal sealed partial class ProjectStore(string path)
{
    private SqliteConnection Open()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, ForeignKeys = true, DefaultTimeout = 2, Pooling = false
        }.ToString());
        try
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "PRAGMA user_version";
            var version = (long)command.ExecuteScalar()!;
            if (version > 8) throw new InvalidDataException("This database requires a newer app.");
            if (version == 0)
            {
                command.CommandText = """
                    BEGIN IMMEDIATE;
                    CREATE TABLE Projects (
                        profile TEXT NOT NULL, id TEXT NOT NULL, name TEXT NOT NULL COLLATE NOCASE,
                        target TEXT NOT NULL, revision INTEGER NOT NULL,
                        PRIMARY KEY(profile,id), UNIQUE(profile,name));
                    CREATE TABLE LastProject (
                        profile TEXT PRIMARY KEY, id TEXT NOT NULL,
                        FOREIGN KEY(profile,id) REFERENCES Projects(profile,id));
                    PRAGMA user_version=1;
                    COMMIT;
                    """;
                command.ExecuteNonQuery();
            }
            if (version < 2)
            {
                command.CommandText = """
                    BEGIN IMMEDIATE;
                    ALTER TABLE Projects ADD COLUMN details TEXT NOT NULL DEFAULT '{}';
                    CREATE TABLE Observations (
                        profile TEXT NOT NULL, project TEXT NOT NULL, revision INTEGER NOT NULL,
                        id TEXT NOT NULL UNIQUE, snapshot TEXT NOT NULL,
                        PRIMARY KEY(profile, project, revision),
                        FOREIGN KEY(profile, project) REFERENCES Projects(profile, id));
                    PRAGMA user_version=2;
                    COMMIT;
                    """;
                command.ExecuteNonQuery();
            }
            if (version < 3)
            {
                command.CommandText = """
                    BEGIN IMMEDIATE;
                    CREATE TABLE Attempts(
                        profile TEXT NOT NULL, project TEXT NOT NULL, id TEXT PRIMARY KEY,
                        previous TEXT NOT NULL REFERENCES Observations(id), observed TEXT NOT NULL UNIQUE REFERENCES Observations(id),
                        proposed TEXT, confirmed TEXT,
                        FOREIGN KEY(profile,project) REFERENCES Projects(profile,id));
                    CREATE TABLE Spend(
                        attempt TEXT NOT NULL REFERENCES Attempts(id) ON DELETE CASCADE,
                        material TEXT NOT NULL, quantity INTEGER NOT NULL, recorded TEXT NOT NULL);
                    PRAGMA user_version=3;
                    COMMIT;
                    """;
                command.ExecuteNonQuery();
            }
            if (version < 4)
            {
                command.CommandText = """
                    BEGIN IMMEDIATE;
                    CREATE TABLE ExchangeHours(hour INTEGER PRIMARY KEY, digest TEXT NOT NULL);
                    CREATE TABLE RecordedPrices(attempt TEXT PRIMARY KEY REFERENCES Attempts(id) ON DELETE CASCADE,
                        snapshot TEXT NOT NULL);
                    PRAGMA user_version=4;
                    COMMIT;
                    """;
                command.ExecuteNonQuery();
            }
            if (version < 5)
            {
                command.CommandText = """
                    BEGIN IMMEDIATE;
                    CREATE TABLE RuleHistory(revision INTEGER PRIMARY KEY, bundle BLOB NOT NULL);
                    CREATE TABLE RuleState(id INTEGER PRIMARY KEY CHECK(id=1), active INTEGER NOT NULL, previous INTEGER NOT NULL);
                    INSERT INTO RuleState VALUES(1,0,0);
                    PRAGMA user_version=5;
                    COMMIT;
                    """;
                command.ExecuteNonQuery();
            }
            if (version < 6)
            {
                command.CommandText = """
                    BEGIN IMMEDIATE;
                    CREATE TABLE RollWeights(id INTEGER PRIMARY KEY CHECK(id=1), data TEXT NOT NULL);
                    PRAGMA user_version=6;
                    COMMIT;
                    """;
                command.ExecuteNonQuery();
            }
            if (version < 7)
            {
                command.CommandText = TabletSchema;
                command.ExecuteNonQuery();
            }
            if (version < 8)
            {
                command.CommandText = """
                    BEGIN IMMEDIATE;
                    CREATE TABLE IF NOT EXISTS TabletImports (digest TEXT PRIMARY KEY, label TEXT NOT NULL, data BLOB NOT NULL);
                    PRAGMA user_version=8;
                    COMMIT;
                    """;
                command.ExecuteNonQuery();
            }
            return db;
        }
        catch { db.Dispose(); throw; }
    }

    public List<CraftProject> List(Guid profile)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT p.id,p.name,p.target,p.revision,p.details FROM Projects p
            LEFT JOIN LastProject l ON p.profile=l.profile
            WHERE p.profile=$profile ORDER BY p.id=l.id DESC,p.name
            """;
        cmd.Parameters.AddWithValue("$profile", profile.ToString());
        using var reader = cmd.ExecuteReader();
        var result = new List<CraftProject>();
        while (reader.Read())
        {
            var target = JsonSerializer.Deserialize<Target>(reader.GetString(2));
            if (target?.Mods == null || !Enum.IsDefined(target.Slot) || target.Mods.Any(string.IsNullOrEmpty))
                throw new InvalidDataException("Unreadable crafting target.");
            result.Add(new(reader.GetGuid(0), profile, reader.GetString(1), target, reader.GetInt64(3))
            {
                Details = JsonSerializer.Deserialize<CraftDetails>(reader.GetString(4))
                    ?? throw new InvalidDataException("Unreadable inspection.")
            });
        }
        return result;
    }

    public void Delete(Guid profile, CraftProject project)
    {
        if (profile != project.Profile) throw new ArgumentException("Project belongs to another character.");
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.Parameters.AddWithValue("$profile", profile.ToString());
        cmd.Parameters.AddWithValue("$id", project.Id.ToString());
        cmd.Parameters.AddWithValue("$revision", project.Revision);
        cmd.CommandText = "DELETE FROM Attempts WHERE profile=$profile AND project=$id";
        cmd.ExecuteNonQuery();
        cmd.CommandText = "DELETE FROM Observations WHERE profile=$profile AND project=$id";
        cmd.ExecuteNonQuery();
        cmd.CommandText = "DELETE FROM LastProject WHERE profile=$profile AND id=$id";
        cmd.ExecuteNonQuery();
        cmd.CommandText = "DELETE FROM Projects WHERE profile=$profile AND id=$id AND revision=$revision";
        if (cmd.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("The project changed. Reopen Crafting and review it first.");
        tx.Commit();
    }

    public CraftProject Save(Guid profile, CraftProject project, CraftMethod? proposed = null)
    {
        if (profile != project.Profile || string.IsNullOrWhiteSpace(project.Name))
            throw new ArgumentException("Choose the character and enter a project name.");
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = project.Revision == 0
            ? "INSERT INTO Projects(profile,id,name,target,revision,details) VALUES($profile,$id,$name,$target,1,$details)"
            : """
              UPDATE Projects SET name=$name,target=$target,details=$details,revision=revision+1
              WHERE profile=$profile AND id=$id AND revision=$version
              """;
        cmd.Parameters.AddWithValue("$profile", profile.ToString());
        cmd.Parameters.AddWithValue("$id", project.Id.ToString());
        cmd.Parameters.AddWithValue("$name", project.Name.Trim());
        cmd.Parameters.AddWithValue("$target", JsonSerializer.Serialize(project.Target));
        cmd.Parameters.AddWithValue("$details", JsonSerializer.Serialize(project.Details));
        if (project.Revision > 0) cmd.Parameters.AddWithValue("$version", project.Revision);
        if (cmd.ExecuteNonQuery() != 1) throw new InvalidOperationException("Reopen Crafting to reload this project.");
        if (project.Details.Current is { } current)
        {
            cmd.CommandText = """
                INSERT INTO Observations VALUES($profile,$id,$revision,$observation,$snapshot)
                ON CONFLICT(id) DO NOTHING
                """;
            cmd.Parameters.AddWithValue("$revision", project.Revision + 1);
            cmd.Parameters.AddWithValue("$observation", current.Id.ToString());
            cmd.Parameters.AddWithValue("$snapshot", JsonSerializer.Serialize(current));
            if (cmd.ExecuteNonQuery() == 1)
            {
                cmd.CommandText = """
                    INSERT INTO Attempts(profile,project,id,previous,observed,proposed)
                    SELECT profile,project,$attempt,id,$observation,$proposed FROM Observations
                    WHERE profile=$profile AND project=$id AND revision<$revision
                    ORDER BY revision DESC LIMIT 1
                    """;
                cmd.Parameters.AddWithValue("$attempt", Guid.NewGuid().ToString());
                cmd.Parameters.AddWithValue("$proposed", (object?)proposed?.Label ?? DBNull.Value);
                cmd.ExecuteNonQuery();
            }
        }
        cmd.CommandText = "INSERT OR REPLACE INTO LastProject VALUES($profile,$id)";
        cmd.ExecuteNonQuery();
        tx.Commit();
        return project with { Name = project.Name.Trim(), Revision = project.Revision + 1 };
    }
}
