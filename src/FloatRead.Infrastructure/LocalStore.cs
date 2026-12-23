using System.Text.Json;
using FloatRead.Models;
using Microsoft.Data.Sqlite;

namespace FloatRead.Infrastructure;

public sealed class LocalStore : IDisposable
{
    private readonly string _settings;
    public string DirectoryPath => Path.GetDirectoryName(_settings)!;
    private readonly SqliteConnection _db;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    static LocalStore() => SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());

    public LocalStore(string directory)
    {
        Directory.CreateDirectory(directory);
        _settings = Path.Combine(directory, "settings.json");
        _db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(directory, "library.db"), Pooling = false, DefaultTimeout = 2
        }.ToString());
        _db.Open();
        using var command = _db.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS books(
              path TEXT PRIMARY KEY COLLATE NOCASE, title TEXT NOT NULL,
              offset_chars INTEGER NOT NULL, pixels REAL NOT NULL,
              fraction REAL NOT NULL, last_read INTEGER NOT NULL
            );
            """;
        command.ExecuteNonQuery();
    }

    public Preferences LoadOptions()
    {
        if (!File.Exists(_settings)) return new();
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(_settings));
            var options = json.RootElement.Deserialize<Preferences>() ?? new();
            if (json.RootElement.ValueKind == JsonValueKind.Object &&
                json.RootElement.TryGetProperty(nameof(Preferences.Paper), out _))
                options.UpgradeLegacyColors(!json.RootElement.TryGetProperty(nameof(Preferences.LightTheme), out _));
            return options;
        }
        catch (JsonException)
        {
            File.Move(_settings, _settings + $".{DateTime.UtcNow.Ticks}.bak");
            return new();
        }
    }

    public void SaveOptions(Preferences options)
    {
        string temp = _settings + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(options, Json));
        File.Move(temp, _settings, true);
    }

    public void SaveProgress(Book book, Position position, double fraction)
    {
        using var command = _db.CreateCommand();
        command.CommandText = """
            INSERT OR REPLACE INTO books(path,title,offset_chars,pixels,fraction,last_read)
            VALUES($path,$title,$offset,$pixels,$fraction,$time);
            """;
        command.Parameters.AddWithValue("$path", book.Path);
        command.Parameters.AddWithValue("$title", book.Title);
        command.Parameters.AddWithValue("$offset", position.Offset);
        command.Parameters.AddWithValue("$pixels", position.Pixels);
        command.Parameters.AddWithValue("$fraction", fraction);
        command.Parameters.AddWithValue("$time", DateTime.UtcNow.Ticks);
        command.ExecuteNonQuery();
    }

    public Position Restore(string path)
    {
        using var command = _db.CreateCommand();
        command.CommandText = "SELECT offset_chars,pixels FROM books WHERE path=$path";
        command.Parameters.AddWithValue("$path", path);
        using var row = command.ExecuteReader();
        return row.Read() ? new(row.GetInt32(0), row.GetDouble(1)) : default;
    }

    public List<History> Recent()
    {
        using var command = _db.CreateCommand();
        command.CommandText = "SELECT path,title,offset_chars,pixels,fraction,last_read FROM books ORDER BY last_read DESC LIMIT 100";
        using var row = command.ExecuteReader();
        var result = new List<History>();
        while (row.Read())
            result.Add(new(row.GetString(0), row.GetString(1), new(row.GetInt32(2), row.GetDouble(3)),
                row.GetDouble(4), new DateTime(row.GetInt64(5), DateTimeKind.Utc).ToLocalTime()));
        return result;
    }

    public void Dispose() => _db.Dispose();
}
