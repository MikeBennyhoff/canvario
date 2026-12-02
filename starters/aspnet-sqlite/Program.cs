using System.Text.Json;
using System.Text.Json.Serialization;
using CanvarioStarter;
using BPS.Canvario;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var db = MyDatabase.OpenSample(AppContext.BaseDirectory);
var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

// Your page: shows the report in a frame. Put the report anywhere in your own pages the same way.
app.MapGet("/", () => Results.Content(
    """
    <!doctype html><meta charset="utf-8"><title>My app</title>
    <h1>My app</h1>
    <iframe src="/report" sandbox style="width:100%;height:900px;border:1px solid #ccc"></iframe>
    """, "text/html"));

// The report: load the recipe, let Canvario run its queries through your database, return the page.
app.MapGet("/report", async (CancellationToken ct) =>
{
    var recipe = JsonSerializer.Deserialize<CanvasRecipe>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "report.json")), jsonOptions)!;
    var problem = CanvasRecipeValidator.ValidateStructure(recipe.Blocks);
    if (problem is not null) return Results.Text("This report is not valid: " + problem, "text/plain", statusCode: 500);

    var html = await CanvasRecipeRenderer.RenderAsync(recipe, db.QueryAsync, ct, CanvasSqlDialect.Sqlite);
    return Results.Content(html, "text/html; charset=utf-8");
}).AddEndpointFilter(async (context, next) =>
{
    // The page carries no script. These headers keep it that way even if the page is changed later.
    context.HttpContext.Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; img-src data:";
    context.HttpContext.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.HttpContext.Response.Headers["Cache-Control"] = "no-store";
    return await next(context);
});

app.Run();

/// <summary>Lets a test host start this app in-process.</summary>
public partial class Program;
