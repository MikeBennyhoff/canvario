using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Canvario.Mcp;

/// <summary>canvario-mcp: a small Model Context Protocol server over standard input and output, so an AI app (Claude Desktop, Cursor and others) can check, draw and read about Canvario report files without copy and paste.
/// INVARIANT: no network, no connection details, no data rows, no SQL. It reads and checks report files the AI names, and writes only a .html page next to the report or in the temp folder.
/// NEVER: an AI or chat inside the viewer; this is the other direction: an AI app calling these tools. SEE: docs/mcp.md, docs/decisions/canvario.md.</summary>
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        // stdout carries the protocol, so every log line goes to stderr
        builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Services.AddMcpServer(o => o.ServerInfo = new() { Name = "canvario", Version = "0.1.1" })
            .WithStdioServerTransport()
            .WithToolsFromAssembly();
        await builder.Build().RunAsync();
        return 0;
    }
}
