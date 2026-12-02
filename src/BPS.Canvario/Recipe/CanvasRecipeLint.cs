using System.Reflection;
using System.Text.Json;

namespace BPS.Canvario;

/// <summary>A non-fatal problem found in a recipe: it still saves and renders, but part of it
/// does not do what its author probably meant.</summary>
public sealed record CanvasLintFinding(string Code, string BlockId, string Path, string Message);

/// <summary>Pure checks over recipe JSON that the typed model cannot see; today, unknown fields.
/// WHY: the JSON reader ignores a property no record declares, so a mistyped or unsupported field (`label` on a KPI) was accepted without a word.
/// INVARIANT: metadata only; nothing here touches rendering, queries or page weight.
/// SEE: docs/decisions/canvas-library.md</summary>
public static class CanvasRecipeLint
{
    private static readonly Dictionary<Type, string[]> KnownByType = new();

    private static string[] Known(Type t)
    {
        lock (KnownByType)
        {
            if (!KnownByType.TryGetValue(t, out var names))
                KnownByType[t] = names = t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(p => p.GetIndexParameters().Length == 0 && p.CanRead && p.Name is not ("EqualityContract" or "IsContainer" or "IsDataLeaf"))
                    .Select(p => p.Name).ToArray();
            return names;
        }
    }

    /// <summary>Every property in <paramref name="recipeJson"/> that the recipe model does not
    /// declare, with its path and the closest declared name when one is near. Names compare
    /// case-insensitively, as the reader does. Returns an empty list for JSON that does not
    /// parse (the normal parse error reports that).</summary>
    public static IReadOnlyList<CanvasLintFinding> UnknownFields(string recipeJson)
    {
        var findings = new List<CanvasLintFinding>();
        JsonDocument doc;
        try { doc = JsonDocument.Parse(recipeJson); }
        catch (JsonException) { return findings; }
        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return findings;
            CheckObject(doc.RootElement, typeof(CanvasRecipe), "", "", findings);
        }
        return findings;
    }

    private static void CheckObject(JsonElement el, Type type, string path, string blockId, List<CanvasLintFinding> findings)
    {
        var known = Known(type);
        var id = blockId;
        if (type == typeof(CanvasRecipeBlock) && el.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String)
            id = idEl.GetString() ?? blockId;

        foreach (var prop in el.EnumerateObject())
        {
            var match = known.FirstOrDefault(k => string.Equals(k, prop.Name, StringComparison.OrdinalIgnoreCase));
            var here = path.Length == 0 ? prop.Name : path + "." + prop.Name;
            if (match is null)
            {
                var near = Closest(prop.Name, known);
                findings.Add(new CanvasLintFinding("unknown_field", id, here,
                    $"'{prop.Name}' is not a field of a {Describe(type)} and was ignored" + (near is null ? "." : $" (did you mean '{ToCamel(near)}'?).")));
                continue;
            }
            Descend(prop.Value, match, type, here, id, findings);
        }
    }

    private static void Descend(JsonElement value, string propName, Type owner, string path, string blockId, List<CanvasLintFinding> findings)
    {
        if (owner.GetProperty(propName) is not { } prop) return;
        var t = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
        if (t == typeof(string) || t.IsPrimitive || t.IsEnum) return;

        var elementType = t.IsGenericType && t.GetGenericArguments().Length == 1 ? t.GetGenericArguments()[0] : null;
        if (value.ValueKind == JsonValueKind.Array && elementType is not null)
        {
            if (!IsRecipeType(elementType)) return;
            var i = 0;
            foreach (var item in value.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object) CheckObject(item, elementType, $"{path}[{i}]", blockId, findings);
                i++;
            }
        }
        else if (value.ValueKind == JsonValueKind.Object && IsRecipeType(t))
        {
            CheckObject(value, t, path, blockId, findings);
        }
    }

    private static bool IsRecipeType(Type t) => t.Namespace == typeof(CanvasRecipe).Namespace && t.IsClass
        && t != typeof(string) && t.Name.StartsWith("Canvas", StringComparison.Ordinal);

    private static string Describe(Type t) => t.Name switch
    {
        nameof(CanvasRecipe) => "recipe",
        nameof(CanvasRecipeBlock) => "block",
        nameof(CanvasLeafQuery) => "block query",
        nameof(CanvasLeafFormat) => "block format",
        nameof(CanvasRecipeFilter) => "filter",
        nameof(CanvasRecipePeriod) => "period",
        nameof(CanvasRecipeJoin) => "join",
        nameof(CanvasSeriesSource) => "series source",
        _ => t.Name,
    };

    private static string ToCamel(string name) => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];

    /// <summary>The declared name within edit distance 2 of <paramref name="name"/>, if any.</summary>
    private static string? Closest(string name, string[] known)
    {
        string? best = null;
        var bestDistance = 3.0;
        var lower = name.ToLowerInvariant();
        foreach (var k in known)
        {
            var kl = k.ToLowerInvariant();
            // The same letters in another order ("lable" for "label") is the likeliest typo: rank it first.
            double d = lower != kl && lower.OrderBy(c => c).SequenceEqual(kl.OrderBy(c => c)) ? 0.5 : Distance(lower, kl);
            if (d < bestDistance) { best = k; bestDistance = d; }
        }
        return best;
    }

    private static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
            for (var j = 1; j <= b.Length; j++)
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
        return d[a.Length, b.Length];
    }
}
