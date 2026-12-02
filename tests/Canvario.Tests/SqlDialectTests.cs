using System.Data.Common;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Canvario.Sources.Csv;
using BPS.Canvario;
using Microsoft.Data.Sqlite;

namespace Canvario.Tests;

/// <summary>SQL dialects: SQL Server text is pinned to the golden file (captured from the library before dialects existed);
/// Postgres, MySQL, SQLite and DuckDB text is pinned inline; SQLite and DuckDB also run every example for real, with no translation.</summary>
public sealed class SqlDialectTests
{
    private static readonly JsonSerializerOptions Opts = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private static string Examples => Path.Combine(AppContext.BaseDirectory, "examples");

    private static IEnumerable<string> ExampleFiles() =>
        Directory.GetFiles(Examples, "*.json").Where(f => Path.GetFileName(f) != "sources.json").OrderBy(f => f, StringComparer.Ordinal);

    private static CanvasRecipe Load(string file) => JsonSerializer.Deserialize<CanvasRecipe>(File.ReadAllText(file), Opts)!;

    /// <summary>Every cell as a display string (the renderer reads text and plain numbers only).</summary>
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

    /// <summary>A runner that sends the SQL to the connection exactly as written. No translation.</summary>
    private static CanvasRecipeRenderer.QueryRunner Direct(DbConnection conn) => (sql, ct) =>
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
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

    // ---- SQL Server: golden ----

    [Fact]
    public void SqlServer_example_sql_is_unchanged_from_before_dialects_existed()
    {
        var sb = new StringBuilder();
        using var conn = CsvSource.Open(Path.Combine(Examples, "data"));
        var inner = CsvSource.RunnerFor(conn);
        foreach (var f in ExampleFiles())
        {
            sb.Append("## ").Append(Path.GetFileName(f)).Append('\n');
            CanvasRecipeRenderer.QueryRunner rec = (sql, ct) => { sb.Append(sql).Append('\n'); return inner(sql, ct); };
            CanvasRecipeRenderer.RenderAsync(Load(f), rec).GetAwaiter().GetResult();
        }
        var golden = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Golden", "sqlserver-example-sql.txt")).Replace("\r\n", "\n");
        Assert.Equal(golden, sb.ToString());
    }

    // ---- Text per dialect ----

    private static CanvasLeafQuery Q(string measure = "Amount", string? dimension = null, int? limit = null, string aggregate = "sum", string? sort = null, string? sortDir = null) =>
        new(Measure: measure, Aggregate: aggregate, Dimension: dimension, Limit: limit, Sort: sort, SortDir: sortDir);

    private static string Sql(CanvasSqlDialect d, Func<string> build) => CanvasSqlDialects.With(d, build);

    [Theory]
    [InlineData(CanvasSqlDialect.SqlServer, "SELECT TOP 5 [Stage], SUM([Amount]) AS Value FROM [crm].[Opp] WHERE [Amount] >= 10 GROUP BY [Stage] ORDER BY Value DESC;")]
    [InlineData(CanvasSqlDialect.Postgres, "SELECT \"Stage\", SUM(\"Amount\") AS \"Value\" FROM \"crm\".\"Opp\" WHERE \"Amount\" >= 10 GROUP BY \"Stage\" ORDER BY \"Value\" DESC LIMIT 5;")]
    [InlineData(CanvasSqlDialect.Sqlite, "SELECT \"Stage\", SUM(\"Amount\") AS \"Value\" FROM \"crm\".\"Opp\" WHERE \"Amount\" >= 10 GROUP BY \"Stage\" ORDER BY \"Value\" DESC LIMIT 5;")]
    [InlineData(CanvasSqlDialect.DuckDb, "SELECT \"Stage\", SUM(\"Amount\") AS \"Value\" FROM \"crm\".\"Opp\" WHERE \"Amount\" >= 10 GROUP BY \"Stage\" ORDER BY \"Value\" DESC LIMIT 5;")]
    [InlineData(CanvasSqlDialect.MySql, "SELECT `Stage`, SUM(`Amount`) AS `Value` FROM `crm`.`Opp` WHERE `Amount` >= 10 GROUP BY `Stage` ORDER BY `Value` DESC LIMIT 5;")]
    public void Series_text_per_dialect(CanvasSqlDialect d, string expected)
    {
        var filters = new[] { new CanvasRecipeFilter("Amount", Min: "10") };
        var sql = Sql(d, () => CanvasSqlQueryBuilder.BuildSeries("Opp", Q(dimension: "Stage", limit: 5, sort: "Value", sortDir: "Descending"), "crm", filters));
        Assert.Equal(expected, sql);
    }

    [Theory]
    [InlineData(CanvasSqlDialect.SqlServer, "SELECT SUM([Amount]) AS [Amount] FROM [Opp];")]
    [InlineData(CanvasSqlDialect.Postgres, "SELECT SUM(\"Amount\") AS \"Amount\" FROM \"Opp\";")]
    [InlineData(CanvasSqlDialect.MySql, "SELECT SUM(`Amount`) AS `Amount` FROM `Opp`;")]
    public void Kpi_text_per_dialect(CanvasSqlDialect d, string expected) =>
        Assert.Equal(expected, Sql(d, () => CanvasSqlQueryBuilder.BuildKpi("Opp", Q())));

    private static CanvasLeafQuery RankedDeltaQuery(int? limit = null) => Q(dimension: "Stage", limit: limit) with
    {
        PriorPeriodColumn = "Closed",
        CurrentPeriodStart = "2024-02-01", CurrentPeriodEndExclusive = "2024-03-01",
        PriorPeriodStart = "2024-01-01", PriorPeriodEndExclusive = "2024-02-01",
    };

    [Theory]
    [InlineData(CanvasSqlDialect.SqlServer, "ISNULL(c.CurVal,0)", "TOP 3 COALESCE(c.[Stage], p.[Stage]) AS [Stage]")]
    [InlineData(CanvasSqlDialect.Postgres, "COALESCE(c.CurVal,0)", "COALESCE(c.\"Stage\", p.\"Stage\") AS \"Stage\"")]
    [InlineData(CanvasSqlDialect.Sqlite, "COALESCE(c.CurVal,0)", "COALESCE(c.\"Stage\", p.\"Stage\") AS \"Stage\"")]
    [InlineData(CanvasSqlDialect.DuckDb, "COALESCE(c.CurVal,0)", "COALESCE(c.\"Stage\", p.\"Stage\") AS \"Stage\"")]
    public void Ranked_delta_uses_the_dialect_null_function_and_limit(CanvasSqlDialect d, string nullFn, string head)
    {
        var sql = Sql(d, () => CanvasSqlQueryBuilder.BuildRankedDelta("Opp", RankedDeltaQuery(3)));
        Assert.Contains(nullFn, sql);
        Assert.Contains(head, sql);
        Assert.Equal(d == CanvasSqlDialect.SqlServer, sql.Contains("TOP 3"));
        Assert.Equal(d != CanvasSqlDialect.SqlServer, sql.EndsWith(" LIMIT 3;"));
    }

    [Fact]
    public void Ranked_delta_on_mysql_says_why_it_cannot_run()
    {
        var ex = Assert.Throws<CanvasRecipeException>(() => Sql(CanvasSqlDialect.MySql, () => CanvasSqlQueryBuilder.BuildRankedDelta("Opp", RankedDeltaQuery())));
        Assert.Contains("FULL OUTER JOIN", ex.Message);
    }

    [Fact]
    public void A_zero_limit_is_still_a_recipe_error_in_every_dialect()
    {
        foreach (var d in Enum.GetValues<CanvasSqlDialect>())
            Assert.Throws<CanvasRecipeException>(() => Sql(d, () => CanvasSqlQueryBuilder.BuildSeries("Opp", Q(dimension: "Stage", limit: 0))));
    }

    [Fact]
    public void The_ambient_dialect_is_restored_after_a_render_scope()
    {
        Assert.Equal(CanvasSqlDialect.SqlServer, CanvasSqlDialects.Current);
        using (CanvasSqlDialects.Begin(CanvasSqlDialect.Postgres))
            Assert.Equal(CanvasSqlDialect.Postgres, CanvasSqlDialects.Current);
        Assert.Equal(CanvasSqlDialect.SqlServer, CanvasSqlDialects.Current);
    }

    // ---- Real databases, no translation ----

    private static string SqlServerHtml(string file)
    {
        using var conn = CsvSource.Open(Path.Combine(Examples, "data"));
        return CanvasRecipeRenderer.RenderAsync(Load(file), CsvSource.RunnerFor(conn)).GetAwaiter().GetResult();
    }

    [Fact]
    public void Every_example_renders_on_DuckDB_with_the_DuckDb_dialect_and_no_translation()
    {
        using var conn = CsvSource.Open(Path.Combine(Examples, "data"));
        foreach (var f in ExampleFiles())
        {
            var html = CanvasRecipeRenderer.RenderAsync(Load(f), Direct(conn), default, CanvasSqlDialect.DuckDb).GetAwaiter().GetResult();
            Assert.Equal(SqlServerHtml(f), html);
        }
    }

    [Fact]
    public void Every_example_renders_on_SQLite_with_the_Sqlite_dialect_and_no_translation()
    {
        using var duck = CsvSource.Open(Path.Combine(Examples, "data"));
        using var lite = new SqliteConnection("Data Source=:memory:");
        lite.Open();
        CopyDuckToSqlite(duck, lite, Path.Combine(Examples, "data"));
        foreach (var f in ExampleFiles())
        {
            var html = CanvasRecipeRenderer.RenderAsync(Load(f), Direct(lite), default, CanvasSqlDialect.Sqlite).GetAwaiter().GetResult();
            Assert.Equal(SqlServerHtml(f), html);
        }
    }

    /// <summary>Copies every CSV table into SQLite, one attached database per schema, so "schema"."table" names work as they do elsewhere.</summary>
    private static void CopyDuckToSqlite(DbConnection duck, SqliteConnection lite, string folder)
    {
        foreach (var dir in Directory.GetDirectories(folder))
        {
            var schema = Path.GetFileName(dir);
            Exec(lite, $"ATTACH DATABASE ':memory:' AS \"{schema}\"");
            foreach (var file in Directory.GetFiles(dir, "*.csv").Concat(Directory.GetFiles(dir, "*.json")))
            {
                var table = Path.GetFileNameWithoutExtension(file);
                using var cmd = duck.CreateCommand();
                cmd.CommandText = $"SELECT * FROM \"{schema}\".\"{table}\"";
                using var r = cmd.ExecuteReader();
                var cols = Enumerable.Range(0, r.FieldCount).Select(i => r.GetName(i)).ToList();
                var types = Enumerable.Range(0, r.FieldCount).Select(i => r.GetFieldType(i)).ToList();
                static string SqlType(Type t) => t == typeof(string) || t == typeof(DateOnly) || t == typeof(DateTime) ? "TEXT"
                    : t == typeof(double) || t == typeof(float) || t == typeof(decimal) ? "REAL" : "INTEGER";
                Exec(lite, $"CREATE TABLE \"{schema}\".\"{table}\" ({string.Join(", ", cols.Select((c, i) => $"\"{c}\" {SqlType(types[i])}"))})");
                using var tx = lite.BeginTransaction();
                while (r.Read())
                {
                    using var ins = lite.CreateCommand();
                    ins.Transaction = tx;
                    ins.CommandText = $"INSERT INTO \"{schema}\".\"{table}\" VALUES ({string.Join(", ", cols.Select((_, i) => "$p" + i))})";
                    for (var i = 0; i < cols.Count; i++)
                    {
                        object? v = r.IsDBNull(i) ? null : r.GetValue(i);
                        v = v switch { DateOnly d => d.ToString("yyyy-MM-dd"), DateTime t => t.ToString("yyyy-MM-dd HH:mm:ss"), _ => v };
                        ins.Parameters.AddWithValue("$p" + i, v ?? DBNull.Value);
                    }
                    ins.ExecuteNonQuery();
                }
                tx.Commit();
            }
        }
    }

    private static void Exec(DbConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}
