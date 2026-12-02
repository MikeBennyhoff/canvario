using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using BPS.Canvario;

namespace Canvario.Viewer;

/// <summary>The JSON Schema of a recipe, generated from the real C# types so the schema cannot drift from the code.
/// INVARIANT: property names are camelCase and enum values keep their names (Kpi, Bar...), as in every example; the reader is case-insensitive.
/// WHY generated: a hand-written schema goes stale; a test compares this output to the committed spec file.
/// SEE: docs/decisions/canvario.md.</summary>
public static class RecipeSchema
{
    public const string SpecVersion = "0.1";

    public static string Generate()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() },
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        };
        var node = JsonSchemaExporter.GetJsonSchemaAsNode(options, typeof(CanvasRecipe));
        if (node is not JsonObject obj) throw new InvalidOperationException("The schema exporter returned no object.");
        var result = new JsonObject
        {
            ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
            ["title"] = $"Canvario recipe (spec v{SpecVersion})",
            ["description"] = "A report recipe: measures and dimensions by name, never SQL. The meaning of each field is in canvario-report-spec.md.",
        };
        foreach (var kv in obj.ToArray())
        {
            obj.Remove(kv.Key);
            result[kv.Key] = kv.Value;
        }
        return result.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
    }
}
