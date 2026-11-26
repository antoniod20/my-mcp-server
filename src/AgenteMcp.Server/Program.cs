using AgenteMcp.Core;
using AgenteMcp.Core.Tools;

// Two transports, same tools:
//   --stdio  → Claude Desktop / Claude Code launch the process and talk over stdin/stdout.
//   default  → Streamable HTTP on /mcp (what will run on Azure).
if (args.Contains("--stdio"))
{
    var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
    {
        Args = args,
        // Claude launches us from an arbitrary working directory: read appsettings next to the binary.
        ContentRootPath = AppContext.BaseDirectory,
    });

    // stdout belongs to the MCP protocol: every log goes to stderr.
    builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);

    builder.Services.AddAgenteMcpCore(builder.Configuration);
    builder.Services.AddMcpServer()
        .WithStdioServerTransport()
        .WithToolsFromAssembly(typeof(DataTools).Assembly);

    await builder.Build().RunAsync();
}
else
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Services.AddAgenteMcpCore(builder.Configuration);
    builder.Services.AddMcpServer()
        .WithHttpTransport(o => o.Stateless = true)
        .WithToolsFromAssembly(typeof(DataTools).Assembly);

    var app = builder.Build();
    app.MapGet("/", () => "AgenteMCP server is running. MCP endpoint: /mcp");
    app.MapMcp("/mcp");
    await app.RunAsync();
}
