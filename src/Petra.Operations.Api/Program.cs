using Confluent.Kafka;
using Microsoft.Azure.Cosmos;
using Petra.Infrastructure;
using Petra.Infrastructure.Audit;
using Petra.Infrastructure.Messaging;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Queue;
using Petra.Infrastructure.Telemetry;
using Petra.Operations.Api.Approvals;
using Petra.Operations.Api.Auth;
using Petra.Operations.Api.Exceptions;
using StackExchange.Redis;

ProcessExit.OnUnhandledException();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddPetraTelemetry(builder.Configuration, "petra-operations-api");

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var authMode = builder.Services.AddPetraAuthentication(builder.Configuration);
builder.Services.AddAuthorization();

builder.Services.AddPetraDbContext(builder.Configuration);

builder.Services.AddSingleton(_ =>
    new ProducerBuilder<string, string>(KafkaClientSettings.CreateProducerConfig(builder.Configuration)).Build());
builder.Services.AddSingleton<IKafkaProducer, KafkaProducer>();
builder.Services.AddHostedService<OutboxPublisher>();

builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    ConnectionMultiplexer.Connect(builder.Configuration["Redis:ConnectionString"] ?? "localhost:6379"));

builder.Services.AddSingleton<IExceptionQueue, RedisExceptionQueue>();
builder.Services.AddSingleton(CosmosClientFactory.Create(builder.Configuration, builder.Environment));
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
app.Logger.WarnIfIdentitiesAreUnverified(authMode);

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