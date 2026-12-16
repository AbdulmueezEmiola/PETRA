
using Azure.Monitor.OpenTelemetry.Exporter;
using Confluent.Kafka;
using Microsoft.Azure.Cosmos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Petra.Contracts.Events;
using Petra.Domain.Exceptions;
using Petra.Domain.Exceptions.Rules;
using Petra.Infrastructure.Audit;
using Petra.Infrastructure.CoreBanking;
using Petra.Infrastructure.Messaging;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Queue;
using Petra.Infrastructure.Telemetry;
using Petra.Processing.Functions;
using Petra.Processing.Functions.Handlers;
using Petra.Processing.Functions.Retry;
using StackExchange.Redis;

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});

builder.Services.AddPetraTelemetry(builder.Configuration, "petra-processing-functions");

if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("APPLICATIONINSIGHTS_CONNECTION_STRING")))
{
    builder.Services.AddOpenTelemetry()
        .UseAzureMonitorExporter();
}


var connStr = builder.Configuration["ConnectionStrings:Petra"]
    ?? throw new InvalidOperationException("ConnectionStrings:Petra is not configured.");
builder.Services.AddDbContext<PetraDbContext>(o => o.UseSqlServer(connStr));
builder.Services.AddScoped<Inbox>();
builder.Services.AddScoped<IEventHandler<PaymentReceived>, PaymentReceivedHandler>();


builder.Services.AddScoped<IPaymentRule, IbanChecksumRule>();
builder.Services.AddScoped<IPaymentRule, DuplicateRule>();
builder.Services.AddScoped<IPaymentRule, ValueDateRule>();
builder.Services.AddScoped<IPaymentRule, AmountLimitRule>();
builder.Services.AddScoped<IPaymentRule, CurrencyRule>();
builder.Services.AddScoped<IPaymentRule, ReconMismatchRule>();
builder.Services.AddScoped<ExceptionQueueRebuilder>();
builder.Services.AddScoped<DlqPublisher>();
builder.Services.AddScoped<DlqReplayer>();

builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddSingleton(_ =>
{
    var endpoint = builder.Configuration["Cosmos:Endpoint"];
    var key = builder.Configuration["Cosmos:Key"];
    var modeString = builder.Configuration["Cosmos:ConnectionMode"] ?? "Gateway";

    var mode = Enum.Parse<ConnectionMode>(modeString, ignoreCase: true);

    var clientOptions = new CosmosClientOptions
    {
        ConnectionMode = mode
    };

    // Same emulator-only cert bypass as Petra.Operations.Api - never applies
    // to a real Cosmos account, which has a CA-signed cert. Gated on
    // IsDevelopment() too: this is a generic host, so that reads DOTNET_ENVIRONMENT,
    // not ASPNETCORE_ENVIRONMENT - see the matching env var on this Deployment.
    if (builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("Cosmos:AllowInvalidCert"))
    {
        clientOptions.HttpClientFactory = () => new HttpClient(new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, _, _, _) => true,
        });
    }

    return new CosmosClient(endpoint, key, clientOptions);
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
builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    ConnectionMultiplexer.Connect(builder.Configuration["Redis:ConnectionString"] ?? ""));
builder.Services.AddKeyedSingleton("rules", (_, _) =>
    BuildConsumer("petra-rules", builder.Configuration["Kafka:BootstrapServers"] ?? ""));

builder.Services.AddKeyedSingleton("audit", (_, _) =>
    BuildConsumer("petra-audit", builder.Configuration["Kafka:BootstrapServers"] ?? ""));

builder.Services.AddKeyedSingleton<IConsumer<string, string>>("queue", (_, _) =>
    BuildConsumer("petra-queue", builder.Configuration["Kafka:BootstrapServers"] ?? ""));
builder.Services.AddKeyedSingleton<IConsumer<string, string>>("corebanking", (_, _) =>
    BuildConsumer("petra-corebanking", builder.Configuration["Kafka:BootstrapServers"] ?? ""));
builder.Services.AddKeyedSingleton("dlq", (_, _) =>
    new ProducerBuilder<string, string>(new ProducerConfig
    {
        BootstrapServers = builder.Configuration["Kafka:BootstrapServers"] ?? "",
    }).Build());

builder.Services.AddKeyedSingleton("rules", (_, _) =>
    new ProducerBuilder<string, string>(new ProducerConfig
    {
        BootstrapServers = builder.Configuration["Kafka:BootstrapServers"] ?? "",
    }).Build());

builder.Services.AddSingleton<IAuditStore, CosmosAuditStore>();
builder.Services.AddSingleton<AuditProjector>();
builder.Services.AddSingleton<IExceptionQueue, RedisExceptionQueue>();
builder.Services.AddSingleton<ExceptionQueueProjector>();
builder.Services.AddSingleton(new RetryPolicy(maxAttempts: 3));

builder.Services.AddHostedService<CoreBankingPosterHost>();
builder.Services.AddHostedService<ExceptionQueueProjectionHost>();
builder.Services.AddHostedService<AuditProjectionHost>();
builder.Services.AddHostedService<KafkaConsumerHost>();
builder.Services.AddHostedService<ExceptionQueueStartupRebuild>();
builder.Services.AddHttpClient<ICoreBankingClient, SoapCoreBankingClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["CoreBanking:BaseUrl"] ?? "");
});
builder.Build().Run();

static IConsumer<string, string> BuildConsumer(string groupId, string bootstrapServers) =>
    new ConsumerBuilder<string, string>(new ConsumerConfig
    {
        BootstrapServers = bootstrapServers,
        GroupId = groupId,
        AutoOffsetReset = AutoOffsetReset.Earliest,
        EnableAutoCommit = false,
    }).Build();