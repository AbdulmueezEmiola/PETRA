using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.AspNetCore;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Queue;
using Petra.Infrastructure.Telemetry;
using Petra.Mcp.Exceptions;
using Petra.Mcp.Reconciliation;
using Petra.Mcp.SemanticMemory;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddPetraTelemetry(builder.Configuration, "petra-mcp");

builder.Services.AddDbContext<PetraDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Petra")));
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
