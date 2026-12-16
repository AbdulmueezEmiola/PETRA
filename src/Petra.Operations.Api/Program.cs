using Confluent.Kafka;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Azure.Cosmos;
using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Messaging;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Queue;
using Petra.Infrastructure.Telemetry;
using Petra.Operations.Api.Approvals;
using Petra.Operations.Api.Auth;
using Petra.Operations.Api.Exceptions;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddPetraTelemetry(builder.Configuration, "petra-operations-api");

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddAuthentication(DevAuthConstants.Scheme)
        .AddScheme<AuthenticationSchemeOptions, DevAuthenticationHandler>(DevAuthConstants.Scheme, null);
}
builder.Services.AddAuthorization();

builder.Services.AddDbContext<PetraDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Petra")));

builder.Services.AddSingleton(_ =>
{
    var config = new ProducerConfig { BootstrapServers = builder.Configuration["Kafka:BootstrapServers"] };
    return new ProducerBuilder<string, string>(config).Build();
});
builder.Services.AddSingleton<IKafkaProducer, KafkaProducer>();
builder.Services.AddHostedService<OutboxPublisher>();

builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    ConnectionMultiplexer.Connect(builder.Configuration["Redis:ConnectionString"] ?? "localhost:6379"));

builder.Services.AddSingleton<IExceptionQueue, RedisExceptionQueue>();
builder.Services.AddSingleton(_ =>
{
    var endpoint = builder.Configuration["Cosmos:Endpoint"] ?? "";
    var key = builder.Configuration["Cosmos:Key"]
        ?? "";
    var mode = Enum.Parse<ConnectionMode>(
        builder.Configuration["Cosmos:ConnectionMode"] ?? "Gateway", ignoreCase: true);
    var options = new CosmosClientOptions { ConnectionMode = mode };
    // The Cosmos emulator's self-signed cert isn't in any trust store inside a
    // container; this only ever gets turned on against that emulator, never a
    // real Cosmos account (which has a CA-signed cert). Gated on IsDevelopment()
    // too, not just the config flag - a stray "true" in a non-local config can't
    // disable cert validation unless the environment also claims to be Development.
    if (builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("Cosmos:AllowInvalidCert"))
    {
        options.HttpClientFactory = () => new HttpClient(new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, _, _, _) => true,
        });
    }
    return new CosmosClient(endpoint, key, options);
});
builder.Services.AddSingleton(sp =>
{
    var client = sp.GetRequiredService<CosmosClient>();
    var databaseName = builder.Configuration["Cosmos:Database"] ?? "";
    var containerName = builder.Configuration["Cosmos:Container"] ?? "";
    if (builder.Configuration.GetValue<bool>("Cosmos:AutoCreate"))
    {
        var database = client.CreateDatabaseIfNotExistsAsync(databaseName).GetAwaiter().GetResult().Database;
        return database.CreateContainerIfNotExistsAsync(containerName, "/paymentId").GetAwaiter().GetResult().Container;
    }
    return client.GetContainer(databaseName, containerName);
});
builder.Services.AddScoped<IExceptionDetailService, ExceptionDetailService>();
builder.Services.AddScoped<IExceptionQueryService, ExceptionQueryService>();
builder.Services.AddScoped<IExceptionTimelineService, ExceptionTimelineService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IApprovalService, ApprovalService>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();
app.MapGet("/health", () => Results.Ok());

app.Run();

public partial class Program;