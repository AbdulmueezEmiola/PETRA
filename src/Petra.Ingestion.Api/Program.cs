using Azure.Storage.Blobs;
using Confluent.Kafka;
using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Messaging;
using Petra.Infrastructure.Persistence;
using Petra.Infrastructure.Storage;
using Petra.Infrastructure.Telemetry;
using Petra.Ingestion.Api.Files;
using Petra.Ingestion.Api.Ingestion;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddPetraTelemetry(builder.Configuration, "petra-ingestion-api");

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddDbContext<PetraDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("Petra")));

builder.Services.AddSingleton(_ =>
{

    var config = new ProducerConfig { BootstrapServers = builder.Configuration["Kafka:BootstrapServers"] };
    return new ProducerBuilder<string, string>(config).Build();
});
builder.Services.AddSingleton<IKafkaProducer, KafkaProducer>();
builder.Services.AddHostedService<OutboxPublisher>();

builder.Services.Configure<BlobStorageOptions>(
    builder.Configuration.GetSection(BlobStorageOptions.SectionName));
builder.Services.AddSingleton(_ => new BlobServiceClient(
    builder.Configuration["BlobStorage:ConnectionString"] ?? "UseDevelopmentStorage=true"));
builder.Services.AddSingleton<IFileStore, BlobFileStore>();

builder.Services.AddScoped<IFileStatusService, FileStatusService>();
builder.Services.AddSingleton<PaymentFileParser>();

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