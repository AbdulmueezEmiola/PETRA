using ModelContextProtocol.AspNetCore;
using Petra.Infrastructure;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Queue;
using Petra.Infrastructure.Telemetry;
using Petra.Mcp.Exceptions;
using Petra.Mcp.Reconciliation;
using Petra.Mcp.SemanticMemory;
using StackExchange.Redis;

ProcessExit.OnUnhandledException();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddPetraTelemetry(builder.Configuration, "petra-mcp");

builder.Services.AddPetraDbContext(builder.Configuration);
builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    ConnectionMultiplexer.Connect(builder.Configuration["Redis:ConnectionString"] ?? "localhost:6379"));
builder.Services.AddSingleton<IExceptionQueue, RedisExceptionQueue>();

builder.Services.AddScoped<McpExceptionReader>();
builder.Services.AddScoped<McpReconciliationReader>();
builder.Services.AddScoped<ResolvedExceptionCorpus>();

builder.Services.AddMcpServer()
    .WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless)
    .WithToolsFromAssembly();

var app = builder.Build();

app.MapMcp("/mcp");
app.MapGet("/health", () => Results.Ok());

app.Run();

public partial class Program;
