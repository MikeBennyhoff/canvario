using System.IO;
using System.Globalization;
using DuckDB.NET.Data;

namespace CanvarioStarterWpf;

/// <summary>THE ONE FILE TO CHANGE to use your own database.
/// Canvario writes SQL; QueryAsync runs it and returns the rows. Your connection lives here and nowhere else.
/// As shipped it reads the repository's invented demo data (CSV files) in memory, with DuckDB: no database to install and no file to create.
/// Rules for the rows: one dictionary per row, column name -> value, and every value a string (or a plain number), never null-as-text.
/// To use your database: replace OpenDemo and the body of QueryAsync with your own driver, and pass the matching CanvasSqlDialect where the report is drawn.</summary>
public sealed class MyDatabase
{
    private readonly DuckDBConnection _demo;
    private readonly object _gate = new();   // one in-memory connection, one query at a time

    private MyDatabase(DuckDBConnection demo) => _demo = demo;

    /// <summary>Loads the demo table the report uses (data/salesforce/Opportunity.csv, copied beside the app by the project file).</summary>
    public static MyDatabase OpenDemo(string folder)
    {
        var csv = Path.Combine(folder, "data", "salesforce", "Opportunity.csv").Replace('\\', '/').Replace("'", "''");
        var conn = new DuckDBConnection("Data Source=:memory:");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"CREATE SCHEMA salesforce; CREATE TABLE salesforce.Opportunity AS SELECT * FROM read_csv_auto('{csv}')";
        cmd.ExecuteNonQuery();
        return new MyDatabase(conn);
    }

    /// <summary>The function Canvario calls for every query on the page.</summary>
    public Task<List<Dictionary<string, object?>>> QueryAsync(string sql, CancellationToken ct)
    {
        lock (_gate)
        {
            using var cmd = _demo.CreateCommand();
            cmd.CommandText = sql;
            using var reader = cmd.ExecuteReader();
            var rows = new List<Dictionary<string, object?>>();
            while (reader.Read())
            {
                ct.ThrowIfCancellationRequested();
                var row = new Dictionary<string, object?>(reader.FieldCount);
                for (var i = 0; i < reader.FieldCount; i++)
                    row[reader.GetName(i)] = reader.IsDBNull(i) ? null : Text(reader.GetValue(i));
                rows.Add(row);
            }
            return Task.FromResult(rows);
        }
    }

    private static string? Text(object value) => value switch
    {
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture),
    };
}
