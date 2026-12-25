using Microsoft.Data.Sqlite;
using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed record DictionaryEntry(
    string Word,
    string Phonetic,
    string Translation,
    string Definition,
    string PartOfSpeech,
    string PackName)
{
    public string DisplayText
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(Phonetic))
            {
                parts.Add($"/{Phonetic.Trim('/')}/");
            }

            if (!string.IsNullOrWhiteSpace(PartOfSpeech))
            {
                parts.Add(PartOfSpeech);
            }

            if (!string.IsNullOrWhiteSpace(Translation))
            {
                parts.Add(Translation.Replace("\\r\\n", Environment.NewLine)
                    .Replace("\\n", Environment.NewLine));
            }
            else if (!string.IsNullOrWhiteSpace(Definition))
            {
                parts.Add(Definition.Replace("\\r\\n", Environment.NewLine)
                    .Replace("\\n", Environment.NewLine));
            }

            return string.Join(Environment.NewLine, parts);
        }
    }
}

public sealed record DictionaryStatistics(
    string PackId,
    string PackName,
    string Version,
    string License,
    long EntryCount,
    long FormCount,
    string DatabaseFile);

public sealed class LocalDictionaryService
{
    private readonly OfflinePackManager _packManager;
    private readonly Func<string?> _selectedPackAccessor;

    public LocalDictionaryService(
        OfflinePackManager packManager,
        Func<string?> selectedPackAccessor)
    {
        _packManager = packManager;
        _selectedPackAccessor = selectedPackAccessor;
    }

    public bool TryLookup(string word, out DictionaryEntry? entry)
    {
        entry = null;
        var normalized = NormalizeQuery(word);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return false;
        }

        var pack = _packManager.GetDictionaryPack(_selectedPackAccessor());
        if (pack is null)
        {
            return false;
        }

        var databaseFile = Path.Combine(pack.Directory, pack.Manifest.DatabaseFile);
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databaseFile,
            Mode = SqliteOpenMode.ReadOnly,
            Cache = SqliteCacheMode.Shared,
            Pooling = true
        }.ToString();

        using var connection = new SqliteConnection(connectionString);
        connection.Open();

        var row = Query(connection, "entries", normalized);
        row ??= Query(connection, "forms", normalized);
        if (row is null)
        {
            return false;
        }

        entry = new DictionaryEntry(
            row.Value.Word,
            row.Value.Phonetic,
            row.Value.Translation,
            row.Value.Definition,
            row.Value.PartOfSpeech,
            pack.Manifest.Name);
        return true;
    }

    public void Warmup()
    {
        var pack = _packManager.GetDictionaryPack(_selectedPackAccessor());
        if (pack is null)
        {
            return;
        }

        var databaseFile = Path.Combine(pack.Directory, pack.Manifest.DatabaseFile);
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databaseFile,
            Mode = SqliteOpenMode.ReadOnly,
            Cache = SqliteCacheMode.Shared,
            Pooling = true
        }.ToString();
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT word_lower FROM entries LIMIT 1";
        command.ExecuteScalar();
    }

    public DictionaryStatistics? GetStatistics()
    {
        var pack = _packManager.GetDictionaryPack(_selectedPackAccessor());
        if (pack is null)
        {
            return null;
        }

        var databaseFile = Path.Combine(pack.Directory, pack.Manifest.DatabaseFile);
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databaseFile,
            Mode = SqliteOpenMode.ReadOnly,
            Cache = SqliteCacheMode.Shared,
            Pooling = true
        }.ToString();
        using var connection = new SqliteConnection(connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT
                (SELECT COUNT(*) FROM entries),
                (SELECT COUNT(*) FROM forms)
            """;
        using var reader = command.ExecuteReader();
        reader.Read();
        return new DictionaryStatistics(
            pack.Manifest.Id,
            pack.Manifest.Name,
            pack.Manifest.Version,
            pack.Manifest.License,
            reader.GetInt64(0),
            reader.GetInt64(1),
            databaseFile);
    }

    private static DictionaryRow? Query(
        SqliteConnection connection,
        string table,
        string normalizedWord)
    {
        var sql = table switch
        {
            "entries" =>
                """
                SELECT word, phonetic, translation, definition, pos
                FROM entries
                WHERE word_lower = $word COLLATE NOCASE
                LIMIT 1
                """,
            "forms" =>
                """
                SELECT e.word, e.phonetic, e.translation, e.definition, e.pos
                FROM forms f
                JOIN entries e ON e.id = f.entry_id
                WHERE f.form_lower = $word COLLATE NOCASE
                LIMIT 1
                """,
            _ => throw new ArgumentOutOfRangeException(nameof(table))
        };

        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$word", normalizedWord);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return new DictionaryRow(
            reader.GetString(0),
            reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
            reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
            reader.IsDBNull(3) ? string.Empty : reader.GetString(3),
            reader.IsDBNull(4) ? string.Empty : reader.GetString(4));
    }

    private static string NormalizeQuery(string word)
    {
        return word
            .Trim()
            .Trim('\'', '"', '“', '”', '‘', '’')
            .ToLowerInvariant();
    }

    private readonly record struct DictionaryRow(
        string Word,
        string Phonetic,
        string Translation,
        string Definition,
        string PartOfSpeech);
}
