using System.Linq;
using System.Text.RegularExpressions;

namespace BPS.Canvario;

/// <summary>Turns a leaf query (column names + an aggregate) into a concrete T-SQL SELECT against one table.
/// INVARIANT: pure and deterministic, no connection or execution, so it is fully unit-testable.
/// NEVER: pass a raw recipe string into SQL unchecked; every identifier is validated against a strict allowlist and every aggregate against a fixed whitelist.
/// WHY: table/column names come from recipe JSON this server did not necessarily author (an earlier session, or a chat request).
/// SEE: docs/decisions/canvas-library.md</summary>
public static class CanvasSqlQueryBuilder
{
    private static readonly Regex IdentifierPattern = new("^[A-Za-z_][A-Za-z0-9_]{0,127}$", RegexOptions.Compiled);

    /// <summary>Filter bound values: a plain integer/decimal (covers int DateKey columns
    /// like yyyymmdd) or an ISO date/datetime literal. Deliberately not "anything" —
    /// this is interpolated directly into SQL text, so the allowlist is the only thing
    /// standing between a recipe's Filters and injection.</summary>
    private static readonly Regex FilterValuePattern = new(
        @"^(-?[0-9]+(\.[0-9]+)?|\d{4}-\d{2}-\d{2}([ T]\d{2}:\d{2}(:\d{2})?)?)$", RegexOptions.Compiled);

    private static readonly HashSet<string> AllowedAggregates =
        new(StringComparer.OrdinalIgnoreCase) { "sum", "count", "avg", "max", "min" };

    /// <summary>Throws <see cref="CanvasRecipeException"/> for anything that isn't a
    /// plain identifier — no brackets, no dots, no whitespace, no SQL keywords smuggled
    /// in via a crafted name.</summary>
    public static string ValidateIdentifier(string name, string what)
    {
        if (string.IsNullOrWhiteSpace(name) || !IdentifierPattern.IsMatch(name))
            throw new CanvasRecipeException($"{what} '{name}' is not a valid identifier.");
        return name;
    }

    private static string ValidateAggregate(string agg)
    {
        if (!AllowedAggregates.Contains(agg))
            throw new CanvasRecipeException(
                $"aggregate '{agg}' is not allowed — must be one of {string.Join(", ", AllowedAggregates)}.");
        return agg.ToUpperInvariant();
    }

    /// <summary>`TOP n`, or nothing; a zero or negative limit is a recipe error (NEVER emit `TOP -5`).</summary>
    private static string TopClause(int? limit) =>
        limit is null ? "" : limit > 0 ? CanvasSqlDialects.TopPrefix(CanvasSqlDialects.Current, limit.Value)
        : throw new CanvasRecipeException($"limit must be a positive number (got {limit}).");

    /// <summary>`LIMIT n` for the dialects that end a statement with it (empty for SQL Server, which uses TOP); same validation as <see cref="TopClause"/>.</summary>
    private static string LimitClause(int? limit) =>
        limit is null ? "" : limit > 0 ? CanvasSqlDialects.LimitSuffix(CanvasSqlDialects.Current, limit.Value)
        : throw new CanvasRecipeException($"limit must be a positive number (got {limit}).");

    /// <summary>Quotes an identifier in the ambient dialect (square brackets for SQL Server; the method name is kept for historical callers).</summary>
    private static string Bracket(string identifier) => CanvasSqlDialects.Quote(CanvasSqlDialects.Current, identifier);

    /// <summary>A result-column alias in the ambient dialect (bare on SQL Server, quoted elsewhere).</summary>
    private static string A(string name) => CanvasSqlDialects.Alias(CanvasSqlDialects.Current, name);

    /// <summary>One small query for <see cref="CanvasJoinCheck"/>: how many values of the join's
    /// right-hand column appear more than once in the joined table (0 means the join cannot
    /// multiply rows). Identifiers are validated like every other builder here.</summary>
    public static string BuildJoinUniquenessCheck(CanvasRecipeJoin join, string? defaultSchema)
    {
        var col = Bracket(ValidateIdentifier(join.RightColumn, "join right column"));
        return $"SELECT COUNT(*) AS {A("Repeated")} FROM (SELECT {col} FROM {QualifiedTable(join.Schema ?? defaultSchema, join.Table)} GROUP BY {col} HAVING COUNT(*) > 1) d;";
    }

    /// <summary>The FROM-clause fragment for a table, optionally schema-qualified: "[table]" when schema is null/blank (byte-identical SQL for
    /// every Build* call that omits schema), or "[schema].[table]". Both parts are validated as plain identifiers, as strictly as the bare table name.
    /// WHY: a warehouse whose tables sit under a non-default schema (for example one kept under a "sales" schema) was unreachable, and no single default schema exists.</summary>
    public static string QualifiedTable(string? schema, string table)
    {
        ValidateIdentifier(table, "table");
        return string.IsNullOrWhiteSpace(schema) ? Bracket(table) : $"{Bracket(ValidateIdentifier(schema, "schema"))}.{Bracket(table)}";
    }

    /// <summary>The "FROM ... [LEFT JOIN ...]" fragment every Build* method uses in
    /// place of a bare <c>FROM {QualifiedTable(...)}</c> — identical output when
    /// <paramref name="join"/> is null (every call site predating CanvasRecipe.Join
    /// stays byte-identical), or adds one validated LEFT JOIN when set. See
    /// <see cref="CanvasRecipe.Join"/> for why this is ONE join, not a list.</summary>
    private static string BuildFromClause(string? schema, string table, CanvasRecipeJoin? join)
    {
        var from = $"FROM {QualifiedTable(schema, table)}";
        if (join is null) return from;

        var joinTable = QualifiedTable(join.Schema ?? schema, join.Table);
        var leftCol = Bracket(ValidateIdentifier(join.LeftColumn, "join left column"));
        var rightCol = Bracket(ValidateIdentifier(join.RightColumn, "join right column"));
        return $"{from} LEFT JOIN {joinTable} ON {QualifiedTable(schema, table)}.{leftCol} = {joinTable}.{rightCol}";
    }

    /// <summary>Throws <see cref="CanvasRecipeException"/> for anything that isn't a
    /// plain number or ISO date/datetime — see <see cref="FilterValuePattern"/>. This is
    /// the ONLY thing standing between a recipe's Filters and SQL injection, since the
    /// value is interpolated as a literal (no parameterized-query seam exists in this
    /// pure/no-I/O builder).</summary>
    public static string ValidateFilterValue(string value, string what)
    {
        if (string.IsNullOrWhiteSpace(value) || !FilterValuePattern.IsMatch(value))
            throw new CanvasRecipeException($"{what} '{value}' is not a valid filter value — use a plain number or an ISO date (yyyy-MM-dd).");
        // A date/datetime literal needs T-SQL quoting; a plain number (e.g. an int
        // DateKey column shaped yyyymmdd, the common case in this codebase's own demo
        // warehouses) must stay bare or it silently becomes a string comparison instead
        // of a numeric one.
        return value.Contains('-') || value.Contains(':') ? $"'{value}'" : value;
    }

    /// <summary>Builds the "WHERE ... AND ..." fragment (or "" when there are no
    /// filters) for a recipe's <see cref="CanvasRecipe.Filters"/> — a closed/half-open
    /// numeric or date range per column, e.g. <c>WHERE [DateKey] >= 20240601 AND
    /// [DateKey] &lt;= 20240630</c>. Every column and value is validated the same
    /// strictly as everywhere else in this file.</summary>
    public static string BuildWhereClause(IReadOnlyList<CanvasRecipeFilter>? filters, string? defaultSchema = null)
    {
        var clauses = WhereClauses(filters, defaultSchema, allowSubquery: true);
        return clauses.Count == 0 ? "" : $"WHERE {string.Join(" AND ", clauses)} ";
    }

    private static List<string> WhereClauses(IReadOnlyList<CanvasRecipeFilter>? filters, string? defaultSchema, bool allowSubquery)
    {
        var clauses = new List<string>();
        if (filters is null || filters.Count == 0) return clauses;
        foreach (var f in filters)
        {
            var col = Bracket(ValidateIdentifier(f.Column, "filter column"));
            if (f.Min is null && f.Max is null && f.MaxExclusive is null && f.In is not { Count: > 0 } && f.NotIn is not { Count: > 0 }
                && f.NotLike is not { Count: > 0 } && f.Subquery is null)
                throw new CanvasRecipeException($"filter on '{f.Column}' needs at least one of Min/Max/MaxExclusive/In/NotIn/NotLike/Subquery.");
            if (f.Max is not null && f.MaxExclusive is not null)
                throw new CanvasRecipeException($"filter on '{f.Column}' sets both Max and MaxExclusive - use one.");
            if (f.In is { Count: > 0 }) clauses.Add($"{col} IN ({string.Join(", ", f.In.Select(v => ListLiteral(v, "filter in")))})");
            // INVARIANT: with KeepNull an exclusion keeps the NULL rows, the same as the answer path (SqlQueryBuilder.ExclusionPredicate). SQL's NOT IN and NOT LIKE drop them, which undercounts.
            if (f.NotIn is { Count: > 0 })
            {
                var notIn = $"{col} NOT IN ({string.Join(", ", f.NotIn.Select(v => ListLiteral(v, "filter notIn")))})";
                clauses.Add(f.KeepNull ? $"({notIn} OR {col} IS NULL)" : notIn);
            }
            if (f.NotLike is { Count: > 0 })
            {
                var notLike = f.NotLike.Select(v => $"{col} NOT LIKE {ListLiteral(v, "filter notLike")}").ToList();
                if (f.KeepNull) clauses.Add($"(({string.Join(" AND ", notLike)}) OR {col} IS NULL)"); else clauses.AddRange(notLike);
            }
            if (f.Min is not null) clauses.Add($"{col} >= {ValidateFilterValue(f.Min, "filter min")}");
            if (f.Max is not null) clauses.Add($"{col} <= {ValidateFilterValue(f.Max, "filter max")}");
            if (f.MaxExclusive is not null) clauses.Add($"{col} < {ValidateFilterValue(f.MaxExclusive, "filter maxExclusive")}");
            if (f.Subquery is { } sq)
            {
                if (!allowSubquery) throw new CanvasRecipeException("a filter inside a subquery cannot carry its own subquery.");
                var inner = WhereClauses(sq.Where, defaultSchema, allowSubquery: false);
                if (inner.Count == 0) throw new CanvasRecipeException($"subquery on '{f.Column}' needs at least one condition.");
                clauses.Add($"{col} IN (SELECT {Bracket(ValidateIdentifier(sq.KeyColumn, "subquery key column"))} FROM {QualifiedTable(sq.Schema ?? defaultSchema, sq.Table)} WHERE {string.Join(" AND ", inner)})");
            }
        }
        return clauses;
    }

    /// <summary>Builds the SELECT for a kpi-strip leaf: one row, one aggregated column
    /// per measure in <see cref="CanvasLeafQuery.Measures"/> (or just <see cref="CanvasLeafQuery.Measure"/>
    /// when no strip is given).</summary>
    public static string BuildKpi(string table, CanvasLeafQuery query, string? schema = null, IReadOnlyList<CanvasRecipeFilter>? filters = null, CanvasRecipeJoin? join = null)
    {
        var agg = ValidateAggregate(query.Aggregate);
        var measures = query.Measures is { Count: > 0 } ? query.Measures : new[] { query.Measure };

        var cols = measures.Select(m =>
        {
            ValidateIdentifier(m, "measure");
            return $"{agg}({Bracket(m)}) AS {Bracket(m)}";
        });

        return $"SELECT {string.Join(", ", cols)} {BuildFromClause(schema, table, join)} {BuildWhereClause(filters, schema)}".TrimEnd() + ";";
    }

    /// <summary>Builds the SELECT for a line/bar leaf: dimension + one aggregated
    /// measure, grouped and sorted.</summary>
    public static string BuildSeries(string table, CanvasLeafQuery query, string? schema = null, IReadOnlyList<CanvasRecipeFilter>? filters = null, CanvasRecipeJoin? join = null)
    {
        if (query.Dimension is null)
            throw new CanvasRecipeException("line/bar leaf needs a Dimension.");
        var dim = ValidateIdentifier(query.Dimension, "dimension");
        var measure = ValidateIdentifier(query.Measure, "measure");
        var agg = ValidateAggregate(query.Aggregate);
        var dir = string.Equals(query.SortDir, "Descending", StringComparison.OrdinalIgnoreCase) ? "DESC" : "ASC";

        // INVARIANT: Sort:"Value" ranks by the aggregate itself (RankedCallout "top movers"); the sort target is the SELECT alias, not a column,
        // so it must NOT be validated as a column or added to GROUP BY (that fails "Invalid column name 'Value'"). A SELECT alias in ORDER BY is valid T-SQL.
        var orderByValueAlias = query.Sort == "Value";
        var sortCol = orderByValueAlias ? null : ValidateIdentifier(query.Sort ?? query.Dimension, "sort column");

        // WHY: SQL Server needs an ORDER BY column aggregated or in GROUP BY. A separate sort column (e.g. MonthSort) is added to GROUP BY beside the dimension;
        // the result shape is unchanged because sort and dimension are 1:1 in the case this exists for.
        var groupBy = orderByValueAlias || sortCol == dim ? Bracket(dim) : $"{Bracket(dim)}, {Bracket(sortCol!)}";
        var orderBy = orderByValueAlias ? A("Value") : Bracket(sortCol!);
        var top = TopClause(query.Limit);
        return $"SELECT {top}{Bracket(dim)}, {agg}({Bracket(measure)}) AS {A("Value")} {BuildFromClause(schema, table, join)} " +
               $"{BuildWhereClause(filters, schema)}GROUP BY {groupBy} ORDER BY {orderBy} {dir}{LimitClause(query.Limit)};";
    }

    /// <summary>The core "one dimension, one aggregated measure" SELECT shape — no
    /// ORDER BY, no TOP, no trailing ";" — shared between <see cref="BuildSeries"/>'s
    /// own sort/limit-wrapped single-table query and <see cref="BuildUnionSeries"/>'s
    /// per-source UNION ALL branches, which have no sort/limit concept of their own
    /// (a branch is pre-aggregated, then the FINAL combined statement is what gets
    /// ordered). Deliberately NOT reused for BuildSeries's own Sort:"Value"/functional-
    /// dependency GROUP BY handling — that complexity is specific to a single leaf's own
    /// sort column and has no meaning inside one UNION branch.</summary>
    private static string BuildAggregateCore(string table, string dimCol, string measure, string agg,
        string? schema, IReadOnlyList<CanvasRecipeFilter>? filters, CanvasRecipeJoin? join)
        => $"SELECT {Bracket(dimCol)}, {agg}({Bracket(measure)}) AS {A("Value")} {BuildFromClause(schema, table, join)} {BuildWhereClause(filters, schema)}GROUP BY {Bracket(dimCol)}";

    /// <summary>See <see cref="CanvasLeafQuery.SeriesSources"/> — ONE chart whose series
    /// come from DIFFERENT tables, merged via a single `UNION ALL` statement (one query,
    /// one round trip, same as any other leaf) rather than multiple queries combined in
    /// C#. Each source's own branch reuses <see cref="BuildAggregateCore"/> — the SAME
    /// validated aggregate-SELECT shape every plain Bar leaf already builds — wrapped to
    /// add a literal series-label column, so the combined result is exactly the
    /// (Dim, Series, Value) shape <see cref="CanvasResultShaper.ShapeSeriesSources"/>
    /// expects; every downstream renderer (stacked bar, heatCells) needs zero changes.
    /// Each source may also carry its own <see cref="CanvasSeriesSource.Join"/> — the
    /// same per-table LEFT JOIN a plain leaf's recipe-wide/block-wide join already
    /// supports — so a transaction-grain fact table can bucket by a dimension column
    /// (e.g. DimDate.MonthLabel) instead of its own raw daily key.</summary>
    public static string BuildUnionSeries(CanvasLeafQuery query, string? schema = null, IReadOnlyList<CanvasRecipeFilter>? filters = null)
    {
        ValidateSeriesSources(query);
        var branches = query.SeriesSources!.Select(src =>
        {
            var dimCol = ValidateIdentifier(src.DimensionColumn ?? query.Dimension!, "dimension");
            var measure = ValidateIdentifier(src.Measure, "measure");
            var agg = ValidateAggregate(src.Aggregate);
            var core = BuildAggregateCore(src.Table, dimCol, measure, agg, src.Schema ?? schema, filters, src.Join);
            // INVARIANT: through ListLiteral like every other label literal: 1-100 printable characters, quote-doubled.
            return $"SELECT {Bracket(dimCol)} AS {A("Dim")}, {ListLiteral(src.SeriesLabel, "seriesLabel")} AS {A("Series")}, {A("Value")} FROM ({core}) t";
        });
        return string.Join(" UNION ALL ", branches) + $" ORDER BY {A("Dim")};";
    }

    /// <summary>Every conflicting-field combination gets its OWN named error — never a
    /// silently-ignored field or a silently-wrong chart. See
    /// <see cref="CanvasLeafQuery.SeriesSources"/>'s own doc comment for why each of
    /// these is mutually exclusive rather than quietly combined or quietly dropped.</summary>
    private static void ValidateSeriesSources(CanvasLeafQuery query)
    {
        if (query.SeriesSources is not { Count: >= 2 })
            throw new CanvasRecipeException(
                "seriesSources leaf needs at least 2 sources — a single source is just an ordinary Bar leaf; omit seriesSources and set measure/table directly.");
        if (query.SeriesDimension is not null)
            throw new CanvasRecipeException(
                "seriesSources is mutually exclusive with seriesDimension — seriesSources already produces one series per source.");
        if (query.Measure != "ignored")
            throw new CanvasRecipeException(
                "seriesSources leaf's own measure is unused — set it to \"ignored\" (same convention a Kpi breakdown leaf already uses for its own unused measure).");
        var labels = new HashSet<string>(StringComparer.Ordinal);
        foreach (var src in query.SeriesSources)
        {
            // NEVER: let two sources share a label: rows are matched back by label, so both segments would show the sum.
            if (!labels.Add(src.SeriesLabel))
                throw new CanvasRecipeException($"seriesSources uses seriesLabel '{src.SeriesLabel}' twice; give each source its own label.");
            if (src.DimensionColumn is null && query.Dimension is null)
                throw new CanvasRecipeException(
                    $"seriesSources leaf needs dimension set, or every source needs its own dimensionColumn — source '{src.SeriesLabel}' has neither.");
        }
    }

    /// <summary>A quoted string literal for an In/NotIn list: no control characters, a sane
    /// length, and the single quote doubled (T-SQL and DuckDB both treat '' as an escaped
    /// quote and neither honours backslash escapes in a standard string).</summary>
    private static string ListLiteral(string value, string what)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 100 || value.Any(char.IsControl))
            throw new CanvasRecipeException($"{what} value '{value}' must be 1-100 printable characters.");
        // WHY: a plain '..' literal is converted to the database code page on SQL Server, so non-Latin text becomes '?'. ASCII stays byte-identical.
        var unicode = CanvasSqlDialects.Current == CanvasSqlDialect.SqlServer && value.Any(c => c > 127) ? "N" : "";
        return $"{unicode}'{EscapeLiteral(value)}'";
    }

    private static string EscapeLiteral(string value) => value.Replace("'", "''");

    /// <summary>Builds the SELECT for a stacked-bar leaf (<see cref="CanvasLeafQuery.SeriesDimension"/>
    /// set): dimension + series + one aggregated measure, one row per (dimension, series) pair.
    /// Same sort-column GROUP BY inclusion reasoning as <see cref="BuildSeries"/>.</summary>
    public static string BuildStackedSeries(string table, CanvasLeafQuery query, string? schema = null, IReadOnlyList<CanvasRecipeFilter>? filters = null, CanvasRecipeJoin? join = null)
    {
        if (query.Dimension is null)
            throw new CanvasRecipeException("stacked bar leaf needs a Dimension.");
        if (query.SeriesDimension is null)
            throw new CanvasRecipeException("BuildStackedSeries called without a SeriesDimension.");
        var dim = ValidateIdentifier(query.Dimension, "dimension");
        var series = ValidateIdentifier(query.SeriesDimension, "series dimension");
        var measure = ValidateIdentifier(query.Measure, "measure");
        var agg = ValidateAggregate(query.Aggregate);
        var dir = string.Equals(query.SortDir, "Descending", StringComparison.OrdinalIgnoreCase) ? "DESC" : "ASC";

        // Same "Value" alias case as BuildSeries — see its comment.
        var orderByValueAlias = query.Sort == "Value";
        var sortCol = orderByValueAlias ? null : ValidateIdentifier(query.Sort ?? query.Dimension, "sort column");

        var groupBy = orderByValueAlias || sortCol == dim
            ? $"{Bracket(dim)}, {Bracket(series)}"
            : $"{Bracket(dim)}, {Bracket(series)}, {Bracket(sortCol!)}";
        var orderBy = orderByValueAlias ? A("Value") : Bracket(sortCol!);
        return $"SELECT {Bracket(dim)}, {Bracket(series)}, {agg}({Bracket(measure)}) AS {A("Value")} {BuildFromClause(schema, table, join)} " +
               $"{BuildWhereClause(filters, schema)}GROUP BY {groupBy} ORDER BY {orderBy} {dir}, {Bracket(series)};";
    }

    /// <summary>Builds the SELECT for a bar leaf's overlay line (<see cref="CanvasLeafQuery.OverlayMeasure"/>):
    /// same dimension buckets as the bars themselves, aggregating the overlay measure instead —
    /// reuses <see cref="BuildSeries"/> against a query record swapped to the overlay fields, so
    /// the two never drift into two different GROUP BY/sort conventions.
    /// INVARIANT: no limit. The bars decide which buckets show; a limited overlay took its own top N, and a bar outside it read 0 on the line.</summary>
    public static string BuildOverlay(string table, CanvasLeafQuery query, string? schema = null, IReadOnlyList<CanvasRecipeFilter>? filters = null, CanvasRecipeJoin? join = null)
    {
        if (query.OverlayMeasure is null)
            throw new CanvasRecipeException("BuildOverlay called without an OverlayMeasure.");
        var overlayQuery = query with { Measure = query.OverlayMeasure, Aggregate = query.OverlayAggregate, Limit = null };
        return BuildSeries(table, overlayQuery, schema, filters, join);
    }

    /// <summary>Builds the SELECT for a bar leaf's SECOND overlay line
    /// (<see cref="CanvasLeafQuery.Overlay2Measure"/>): same dimension buckets as the bars,
    /// same reuse-of-<see cref="BuildSeries"/> approach as <see cref="BuildOverlay"/>.</summary>
    public static string BuildOverlay2(string table, CanvasLeafQuery query, string? schema = null, IReadOnlyList<CanvasRecipeFilter>? filters = null, CanvasRecipeJoin? join = null)
    {
        if (query.Overlay2Measure is null)
            throw new CanvasRecipeException("BuildOverlay2 called without an Overlay2Measure.");
        var overlayQuery = query with { Measure = query.Overlay2Measure, Aggregate = query.Overlay2Aggregate, Limit = null };
        return BuildSeries(table, overlayQuery, schema, filters, join);
    }

    /// <summary>Builds the SELECT for a kpi breakdown leaf (<see cref="CanvasLeafQuery.BreakdownDimension"/>):
    /// one row per category, a COUNT alongside a SUMmed $ measure.</summary>
    public static string BuildBreakdown(string table, CanvasLeafQuery query, string? schema = null, IReadOnlyList<CanvasRecipeFilter>? filters = null, CanvasRecipeJoin? join = null)
    {
        if (query.BreakdownDimension is null)
            throw new CanvasRecipeException("BuildBreakdown called without a BreakdownDimension.");
        if (query.BreakdownCountColumn is null)
            throw new CanvasRecipeException("kpi breakdown leaf needs a BreakdownCountColumn.");
        if (query.BreakdownValueMeasure is null)
            throw new CanvasRecipeException("kpi breakdown leaf needs a BreakdownValueMeasure.");
        var dim = ValidateIdentifier(query.BreakdownDimension, "breakdown dimension");
        var countCol = ValidateIdentifier(query.BreakdownCountColumn, "breakdown count column");
        var valueMeasure = ValidateIdentifier(query.BreakdownValueMeasure, "breakdown value measure");

        return $"SELECT {Bracket(dim)}, COUNT({Bracket(countCol)}) AS {A("Cnt")}, SUM({Bracket(valueMeasure)}) AS {A("Value")} " +
               $"{BuildFromClause(schema, table, join)} {BuildWhereClause(filters, schema)}GROUP BY {Bracket(dim)} ORDER BY {Bracket(dim)};";
    }

    /// <summary>The "SELECT DISTINCT [distinctBy], [measure] AS {A("Value")} FROM ... WHERE ..."
    /// fragment <see cref="BuildPlan"/>/<see cref="BuildTotal"/> aggregate OVER, when a
    /// DistinctByColumn is given — dedupes (distinctBy, measure) pairs before the outer
    /// aggregate runs, so a measure that repeats once per row of some OTHER dimension
    /// (e.g. a per-month Budget repeated across every RAG category row within that
    /// month) is counted once per true value, not once per repeated row. See
    /// CanvasLeafQuery.PlanDistinctByColumn for the bug this fixes.</summary>
    private static string DedupedSource(string measure, string distinctByCol, string table, string? schema, IReadOnlyList<CanvasRecipeFilter>? filters, CanvasRecipeJoin? join)
    {
        var distinctBy = Bracket(ValidateIdentifier(distinctByCol, "distinct-by column"));
        var inner = $"SELECT DISTINCT {distinctBy}, {Bracket(measure)} AS {A("Value")} {BuildFromClause(schema, table, join)} {BuildWhereClause(filters, schema)}".TrimEnd();
        return $"({inner})";
    }

    /// <summary>Builds the SELECT for a kpi breakdown's optional Plan comparison figure:
    /// one aggregated value over the WHOLE table, no grouping — mirrors <see cref="BuildKpi"/>
    /// for a single measure. When <see cref="CanvasLeafQuery.PlanDistinctByColumn"/> is set,
    /// aggregates over a DISTINCT-deduped source instead of the raw table — see
    /// <see cref="DedupedSource"/> and the field's own doc comment for the fan-out bug this
    /// fixes. Byte-identical to before that field existed when it's left null.</summary>
    public static string BuildPlan(string table, CanvasLeafQuery query, string? schema = null, IReadOnlyList<CanvasRecipeFilter>? filters = null, CanvasRecipeJoin? join = null)
    {
        if (query.PlanMeasure is null)
            throw new CanvasRecipeException("BuildPlan called without a PlanMeasure.");
        var measure = ValidateIdentifier(query.PlanMeasure, "plan measure");
        var agg = ValidateAggregate(query.PlanAggregate);

        if (query.PlanDistinctByColumn is { } distinctByCol)
        {
            var source = DedupedSource(measure, distinctByCol, table, schema, filters, join);
            return $"SELECT {agg}({Bracket("Value")}) AS {A("Value")} FROM {source} t;";
        }
        return $"SELECT {agg}({Bracket(measure)}) AS {A("Value")} {BuildFromClause(schema, table, join)} {BuildWhereClause(filters, schema)}".TrimEnd() + ";";
    }

    /// <summary>Builds the SELECT for a kpi's optional Total row: one aggregate row (COUNT
    /// + SUM, same two-column shape as a single BuildBreakdown row) over the WHOLE filtered
    /// table, no grouping — mirrors BuildPlan's "one row, no grouping" scope, but carries
    /// BOTH a count and a $ value the way a breakdown row does (e.g. "143  $2.20M"), unlike
    /// Plan's single figure. Either TotalCountColumn or TotalValueMeasure may be omitted
    /// (the omitted half is a literal 0, not a query error) — a Total row showing only a
    /// count or only a $ figure is a real, valid shape.
    ///
    /// When <see cref="CanvasLeafQuery.TotalDistinctByColumn"/> is set, the VALUE half runs
    /// as an independent scalar subquery over a DISTINCT-deduped source (same fix as
    /// BuildPlan) — the COUNT half is untouched either way, since "how many rows" is
    /// exactly what a raw-table COUNT already means; the fan-out risk is specific to
    /// summing a value that repeats across rows, not to counting them. The two halves
    /// necessarily become independent scalar subqueries rather than one shared FROM once
    /// only one of them needs deduping.</summary>
    public static string BuildTotal(string table, CanvasLeafQuery query, string? schema = null, IReadOnlyList<CanvasRecipeFilter>? filters = null, CanvasRecipeJoin? join = null)
    {
        if (query.TotalCountColumn is null && query.TotalValueMeasure is null)
            throw new CanvasRecipeException("BuildTotal called without TotalCountColumn/TotalValueMeasure.");

        if (query.TotalDistinctByColumn is { } distinctByCol && query.TotalValueMeasure is not null)
        {
            var countSubquery = query.TotalCountColumn is { } cc
                ? "(" + $"SELECT COUNT({Bracket(ValidateIdentifier(cc, "total count column"))}) {BuildFromClause(schema, table, join)} {BuildWhereClause(filters, schema)}".TrimEnd() + ")"
                : "0";
            var valueMeasure = ValidateIdentifier(query.TotalValueMeasure, "total value measure");
            var source = DedupedSource(valueMeasure, distinctByCol, table, schema, filters, join);
            return $"SELECT {countSubquery} AS {A("Cnt")}, (SELECT SUM({Bracket("Value")}) FROM {source} t) AS {A("Value")};";
        }

        var countSql = query.TotalCountColumn is { } c2 ? $"COUNT({Bracket(ValidateIdentifier(c2, "total count column"))})" : "0";
        var valueSql = query.TotalValueMeasure is { } vm ? $"SUM({Bracket(ValidateIdentifier(vm, "total value measure"))})" : "0";
        return $"SELECT {countSql} AS {A("Cnt")}, {valueSql} AS {A("Value")} {BuildFromClause(schema, table, join)} {BuildWhereClause(filters, schema)}".TrimEnd() + ";";
    }

    /// <summary>Builds the SELECT for a table/matrix leaf: same shape as a series query
    /// (a true two-dimension crosstab is a named, not-yet-built v1 gap — see the plan's
    /// Table/Matrix coverage note). Throws rather than silently dropping
    /// <see cref="CanvasLeafQuery.ColumnDimension"/> when a caller actually asks for
    /// one — a recipe that names a real constraint and gets it silently ignored is the
    /// same "unresolved_filter" defect class the answer-question ladder exists to
    /// surface loudly elsewhere in this codebase, not a place to be quiet about it.</summary>
    public static string BuildTable(string table, CanvasLeafQuery query, string? schema = null, IReadOnlyList<CanvasRecipeFilter>? filters = null, CanvasRecipeJoin? join = null)
    {
        if (query.ColumnDimension is not null)
            throw new CanvasRecipeException(
                "matrix ColumnDimension (a true two-dimension crosstab) is not yet built — " +
                "it is not supported yet. Omit ColumnDimension for a one-dimension table.");
        return BuildSeries(table, query, schema, filters, join);
    }

    /// <summary>RankedCallout slice #2 — see <see cref="CanvasLeafQuery.PriorPeriodColumn"/>.
    /// Two independently-aggregated windows (current, prior) over the SAME (table,
    /// dimension, measure), FULL OUTER JOINed on the dimension so a category present in
    /// only one window still shows up (its missing side reads as 0, via ISNULL — a
    /// genuine "went from something to nothing" or "brand new this period" mover, not a
    /// row to silently drop), producing the SAME (dimension, Value) shape BuildSeries/
    /// BuildTable already produce — Value is just (current - prior) here instead of a
    /// plain aggregate. ShapeTable/RankedCallout downstream need no changes at all: they
    /// already handle a signed Value column (the ▲/▼ arrow exists precisely because a
    /// Table's Value was always allowed to be negative).</summary>
    public static string BuildRankedDelta(string table, CanvasLeafQuery query, string? schema = null, IReadOnlyList<CanvasRecipeFilter>? filters = null, CanvasRecipeJoin? join = null)
    {
        if (query.Dimension is null)
            throw new CanvasRecipeException("ranked-delta leaf needs a Dimension.");
        if (query.PriorPeriodColumn is null || query.CurrentPeriodStart is null || query.CurrentPeriodEndExclusive is null
            || query.PriorPeriodStart is null || query.PriorPeriodEndExclusive is null)
            throw new CanvasRecipeException(
                "ranked-delta leaf needs PriorPeriodColumn plus all four of CurrentPeriodStart/CurrentPeriodEndExclusive/PriorPeriodStart/PriorPeriodEndExclusive.");

        var dim = ValidateIdentifier(query.Dimension, "dimension");
        var dateCol = ValidateIdentifier(query.PriorPeriodColumn, "prior-period column");
        var measure = ValidateIdentifier(query.Measure, "measure");
        var agg = ValidateAggregate(query.Aggregate);
        var dir = string.Equals(query.SortDir, "Ascending", StringComparison.OrdinalIgnoreCase) ? "ASC" : "DESC";

        var currentFilters = AppendRangeFilter(filters, dateCol, query.CurrentPeriodStart, query.CurrentPeriodEndExclusive);
        var priorFilters = AppendRangeFilter(filters, dateCol, query.PriorPeriodStart, query.PriorPeriodEndExclusive);
        var from = BuildFromClause(schema, table, join);

        var currentSql = $"SELECT {Bracket(dim)}, {agg}({Bracket(measure)}) AS CurVal {from} {BuildWhereClause(currentFilters, schema)}GROUP BY {Bracket(dim)}".TrimEnd();
        var priorSql = $"SELECT {Bracket(dim)}, {agg}({Bracket(measure)}) AS PriorVal {from} {BuildWhereClause(priorFilters, schema)}GROUP BY {Bracket(dim)}".TrimEnd();

        if (CanvasSqlDialects.Current == CanvasSqlDialect.MySql)
            throw new CanvasRecipeException("a ranked-delta (period over period) leaf needs FULL OUTER JOIN, which MySQL does not have; use another dialect for this leaf.");
        var top = TopClause(query.Limit);
        return $"SELECT {top}COALESCE(c.{Bracket(dim)}, p.{Bracket(dim)}) AS {Bracket(dim)}, " +
               $"({CanvasSqlDialects.NullToZero(CanvasSqlDialects.Current, "c.CurVal")} - {CanvasSqlDialects.NullToZero(CanvasSqlDialects.Current, "p.PriorVal")}) AS {A("Value")} " +
               $"FROM ({currentSql}) c FULL OUTER JOIN ({priorSql}) p ON c.{Bracket(dim)} = p.{Bracket(dim)} " +
               $"ORDER BY ABS({CanvasSqlDialects.NullToZero(CanvasSqlDialects.Current, "c.CurVal")} - {CanvasSqlDialects.NullToZero(CanvasSqlDialects.Current, "p.PriorVal")}) {dir}{LimitClause(query.Limit)};";
    }

    /// <summary>Appends one half-open range filter to a recipe's existing filter list —
    /// used by <see cref="BuildRankedDelta"/> to layer a window's own date range onto
    /// whatever other (non-date) filters the recipe already carries, without mutating the
    /// caller's list. Same append-not-replace pattern <see cref="CanvasRecipeRenderer.MergePeriod"/>
    /// uses for the ordinary recipe-wide Period sugar.</summary>
    private static IReadOnlyList<CanvasRecipeFilter> AppendRangeFilter(
        IReadOnlyList<CanvasRecipeFilter>? filters, string column, string start, string endExclusive)
    {
        var rangeFilter = new CanvasRecipeFilter(column, Min: start, MaxExclusive: endExclusive);
        return filters is null or { Count: 0 } ? new[] { rangeFilter } : filters.Append(rangeFilter).ToList();
    }
}

/// <summary>Raised for a malformed recipe — an unresolvable identifier, a disallowed
/// aggregate, a leaf missing a field its block type requires. Never silently ignored.</summary>
public sealed class CanvasRecipeException(string message) : Exception(message);
