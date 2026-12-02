namespace BPS.Canvario;

/// <summary>The SQL flavor a recipe's queries are written in. SqlServer is the default and its text never changes.
/// INVARIANT: SqlServer output is byte-identical to what the builder produced before dialects existed.
/// WHY: existing callers all run SQL Server text and must not change; a developer's own database may be another flavor.</summary>
public enum CanvasSqlDialect
{
    SqlServer = 0,
    Postgres,
    Sqlite,
    DuckDb,
    MySql,
}

/// <summary>Per-flavor SQL pieces: identifier quoting, row limit, null-to-zero function.
/// INVARIANT: pure functions, no connection. The ambient <see cref="Current"/> value is read by <see cref="CanvasSqlQueryBuilder"/>.
/// NEVER: change the SqlServer branch of any member (golden tests pin it).
/// WHY ambient: the renderer calls the builder from about thirty places; one setting per render keeps every call site unchanged.</summary>
public static class CanvasSqlDialects
{
    private static readonly AsyncLocal<CanvasSqlDialect?> Ambient = new();

    /// <summary>The dialect for the render in progress (SqlServer when none is set).</summary>
    public static CanvasSqlDialect Current => Ambient.Value ?? CanvasSqlDialect.SqlServer;

    /// <summary>Runs <paramref name="body"/> with <paramref name="dialect"/> as the ambient dialect, then restores the previous one.</summary>
    public static T With<T>(CanvasSqlDialect dialect, Func<T> body)
    {
        var previous = Ambient.Value;
        Ambient.Value = dialect;
        try { return body(); }
        finally { Ambient.Value = previous; }
    }

    /// <summary>Sets the ambient dialect until the returned scope is disposed.</summary>
    public static IDisposable Begin(CanvasSqlDialect dialect)
    {
        var previous = Ambient.Value;
        Ambient.Value = dialect;
        return new Scope(previous);
    }

    private sealed class Scope(CanvasSqlDialect? previous) : IDisposable
    {
        public void Dispose() => Ambient.Value = previous;
    }

    /// <summary>Quotes an already-validated identifier.</summary>
    public static string Quote(CanvasSqlDialect d, string identifier) => d switch
    {
        CanvasSqlDialect.SqlServer => $"[{identifier}]",
        CanvasSqlDialect.MySql => $"`{identifier}`",
        _ => $"\"{identifier}\"",
    };

    /// <summary>A result-column alias. SqlServer keeps the bare word it always had; the others quote it so Postgres does not fold it to lower case.</summary>
    public static string Alias(CanvasSqlDialect d, string name) => d == CanvasSqlDialect.SqlServer ? name : Quote(d, name);

    /// <summary>"SELECT TOP n " on SQL Server, empty elsewhere (those flavors end the statement with LIMIT).</summary>
    public static string TopPrefix(CanvasSqlDialect d, int n) =>
        d == CanvasSqlDialect.SqlServer ? $"TOP {n.ToString(System.Globalization.CultureInfo.InvariantCulture)} " : "";

    /// <summary>" LIMIT n" for every flavor except SqlServer, which uses <see cref="TopPrefix"/>.</summary>
    public static string LimitSuffix(CanvasSqlDialect d, int n) =>
        d == CanvasSqlDialect.SqlServer ? "" : $" LIMIT {n.ToString(System.Globalization.CultureInfo.InvariantCulture)}";

    /// <summary>The null-to-value function: ISNULL on SqlServer, COALESCE elsewhere.</summary>
    public static string NullToZero(CanvasSqlDialect d, string expr) =>
        d == CanvasSqlDialect.SqlServer ? $"ISNULL({expr},0)" : $"COALESCE({expr},0)";
}
