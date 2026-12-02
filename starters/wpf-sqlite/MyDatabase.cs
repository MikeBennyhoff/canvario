using System.IO;
using System.Globalization;
using Microsoft.Data.Sqlite;

namespace CanvarioStarterWpf;

/// <summary>THE ONE FILE TO CHANGE to use your own database.
/// Canvario writes SQL; this class runs it and returns the rows. Your connection lives here and nowhere else.
/// Rules for the rows: one dictionary per row, column name -> value, and every value a string (or a plain number), never null-as-text.
/// To use another database: replace the connection and the reader, and pass the matching CanvasSqlDialect in Program.cs.</summary>
public sealed class MyDatabase
{
    private readonly string _connectionString;

    public MyDatabase(string connectionString) => _connectionString = connectionString;

    /// <summary>Creates the file from seed.sql the first time (sample data only).</summary>
    public static MyDatabase OpenSample(string folder)
    {
        var file = Path.Combine(folder, "sample.db");
        var db = new MyDatabase($"Data Source={file}");
        if (!File.Exists(file))
        {
            using var conn = new SqliteConnection(db._connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = File.ReadAllText(Path.Combine(folder, "seed.sql"));
            cmd.ExecuteNonQuery();
        }
        return db;
    }

    /// <summary>The function Canvario calls for every query on the page.</summary>
    public async Task<List<Dictionary<string, object?>>> QueryAsync(string sql, CancellationToken ct)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var rows = new List<Dictionary<string, object?>>();
        while (await reader.ReadAsync(ct))
        {
            var row = new Dictionary<string, object?>(reader.FieldCount);
            for (var i = 0; i < reader.FieldCount; i++)
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture);
            rows.Add(row);
        }
        return rows;
    }
}
