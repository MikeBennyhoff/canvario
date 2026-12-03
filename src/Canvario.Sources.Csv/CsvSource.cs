using System.Text.RegularExpressions;
using BPS.Canvario;
using DuckDB.NET.Data;

namespace Canvario.Sources.Csv;

/// <summary>A Canvas QueryRunner over a folder of CSV files (folder\schema\table.csv), loaded into a private in-memory DuckDB; the renderer's T-SQL is translated.
/// INVARIANT: read-only; only the renderer's generated SELECTs run, plus one CREATE TABLE per CSV at open.
/// WHY separate from the sample-data reader of the BPS server product: that class stays untouched so the two cannot break each other; they may be merged later.
/// SEE: docs/decisions/canvario.md.</summary>
public static class CsvSource
{
    private static readonly Regex Bracketed = new(@"\[(\w+)\]", RegexOptions.Compiled);
    private static readonly Regex Top = new(@"^\s*SELECT\s+TOP\s+(\d+)\s+", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // INVARIANT: only the two null-to-zero calls of the period-movers query, matched whole, so text inside a filter value is never rewritten.
    private static readonly Regex PeriodNullToZero = new(@"\bISNULL\((c\.CurVal|p\.PriorVal),0\)", RegexOptions.Compiled);

    /// <summary>T-SQL as CanvasSqlQueryBuilder emits it -> DuckDB.</summary>
    public static string Translate(string sql)
    {
        var s = Bracketed.Replace(sql.Trim().TrimEnd(';'), "\"$1\"");
        s = PeriodNullToZero.Replace(s, "COALESCE($1,0)");
        var m = Top.Match(s);
        return m.Success ? $"SELECT {s[m.Length..]} LIMIT {m.Groups[1].Value}" : s;
    }

    /// <summary>The largest single data file (CSV or JSON) that is loaded.</summary>
    public const long MaxCsvBytes = 100L * 1024 * 1024;

    /// <summary>Opens an in-memory database with every CSV under <paramref name="folder"/> loaded; dispose when done.
    /// A link (symlink or junction) in the folder tree is refused, and so is a data file over <see cref="MaxCsvBytes"/>.
    /// A table is a .csv (first row = column names) or a .json (an array of row objects); a table with both is refused.</summary>
    public static DuckDBConnection Open(string folder)
    {
        if (!Directory.Exists(folder))
            throw new DirectoryNotFoundException($"CSV folder not found: {folder}");
        RefuseLink(new DirectoryInfo(folder));

        var conn = new DuckDBConnection("Data Source=:memory:");
        conn.Open();
        try
        {
            foreach (var dir in Directory.GetDirectories(folder))
            {
                RefuseLink(new DirectoryInfo(dir));
                var schema = Ident(Path.GetFileName(dir));
                Exec(conn, $"CREATE SCHEMA IF NOT EXISTS \"{schema}\"");
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var file in Directory.GetFiles(dir, "*.csv").Concat(Directory.GetFiles(dir, "*.json")).OrderBy(f => f, StringComparer.Ordinal))
                {
                    var info = new FileInfo(file);
                    RefuseLink(info);
                    if (info.Length > MaxCsvBytes)
                        throw new InvalidOperationException($"'{info.Name}' is larger than {MaxCsvBytes / 1024 / 1024} MB, which is more than the viewer loads.");
                    var table = Ident(Path.GetFileNameWithoutExtension(file));
                    if (!seen.Add(table))
                        throw new InvalidOperationException($"Table '{schema}.{table}' exists as both a .csv and a .json file; keep one.");
                    var path = file.Replace('\\', '/').Replace("'", "''");
                    var reader = info.Extension.Equals(".json", StringComparison.OrdinalIgnoreCase)
                        ? $"read_json_auto('{path}', format='array')"
                        : $"read_csv_auto('{path}')";
                    Exec(conn, $"CREATE TABLE \"{schema}\".\"{table}\" AS SELECT * FROM {reader}");
                }
            }
            return conn;
        }
        catch
        {
            conn.Dispose();
            throw;
        }
    }

    public static CanvasRecipeRenderer.QueryRunner RunnerFor(DuckDBConnection conn) =>
        (sql, ct) =>
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = Translate(sql);
            using var r = cmd.ExecuteReader();
            var rows = new List<Dictionary<string, object?>>();
            while (r.Read())
            {
                var row = new Dictionary<string, object?>(r.FieldCount);
                for (var i = 0; i < r.FieldCount; i++) row[r.GetName(i)] = r.IsDBNull(i) ? null : Cell(r.GetValue(i));
                rows.Add(row);
            }
            return Task.FromResult(rows);
        };

    /// <summary>Every cell as a display string, exactly like FabricSqlConnector does for a real warehouse: CanvasResultShaper only parses
    /// string/double/decimal/int/long, so a typed DuckDB value (SUM() comes back as a 128-bit integer) would silently read as 0.</summary>
    private static string Cell(object v) => v switch
    {
        string s => s,
        DateOnly d => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        DateTime t => t.TimeOfDay == TimeSpan.Zero
            ? t.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)
            : t.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => v.ToString() ?? "",
    };

    /// <summary>A link could lead out of the data folder, so none is followed.</summary>
    private static void RefuseLink(FileSystemInfo item)
    {
        if (item.Attributes.HasFlag(FileAttributes.ReparsePoint) || item.LinkTarget is not null)
            throw new InvalidOperationException($"'{item.Name}' is a link; links are not followed. Put the real files in the data folder.");
    }

    private static string Ident(string name) =>
        Regex.IsMatch(name, @"^\w+$") ? name : throw new InvalidOperationException($"Bad CSV folder or file name '{name}': use letters, digits and underscores only.");

    private static void Exec(DuckDBConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}
