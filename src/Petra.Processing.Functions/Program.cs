
using Confluent.Kafka;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Petra.Contracts.Events;
using Petra.Domain.Exceptions;
using Petra.Domain.Exceptions.Rules;
using Petra.Infrastructure;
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

ProcessExit.OnUnhandledException();

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});

builder.Services.AddPetraTelemetry(builder.Configuration, "petra-processing-functions");

builder.Services.AddPetraDbContext(builder.Configuration);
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
builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
    ConnectionMultiplexer.Connect(builder.Configuration["Redis:ConnectionString"] ?? ""));
builder.Services.AddKeyedSingleton("rules", (_, _) =>
    new ConsumerBuilder<string, string>(KafkaClientSettings.CreateConsumerConfig(builder.Configuration, "petra-rules")).Build());

builder.Services.AddKeyedSingleton("audit", (_, _) =>
    new ConsumerBuilder<string, string>(KafkaClientSettings.CreateConsumerConfig(builder.Configuration, "petra-audit")).Build());

builder.Services.AddKeyedSingleton<IConsumer<string, string>>("queue", (_, _) =>
    new ConsumerBuilder<string, string>(KafkaClientSettings.CreateConsumerConfig(builder.Configuration, "petra-queue")).Build());
builder.Services.AddKeyedSingleton<IConsumer<string, string>>("corebanking", (_, _) =>
    new ConsumerBuilder<string, string>(KafkaClientSettings.CreateConsumerConfig(builder.Configuration, "petra-corebanking")).Build());
builder.Services.AddSingleton(_ =>
    new ProducerBuilder<string, string>(KafkaClientSettings.CreateProducerConfig(builder.Configuration)).Build());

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
