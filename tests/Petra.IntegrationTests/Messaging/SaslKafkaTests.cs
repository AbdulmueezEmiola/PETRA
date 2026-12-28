using System.Collections.Concurrent;
using Confluent.Kafka;
using Microsoft.Extensions.Configuration;
using Petra.Infrastructure.Messaging;
using Testcontainers.Kafka;

namespace Petra.IntegrationTests.Messaging;

/// <summary>
/// Login only: the broker uses SASL without TLS, because the clients have no
/// setting for trusting a test certificate.
/// </summary>
public sealed class SaslKafkaTests : IAsyncLifetime
{
    private const string Username = "petra";
    private const string Password = "correct-password";

    // Clients connect through Testcontainers' PLAINTEXT listener; requiring a
    // login there leaves the broker's internal listeners alone.
    private readonly KafkaContainer _kafka = new KafkaBuilder("apache/kafka:4.3.1")
        .WithEnvironment("KAFKA_LISTENER_SECURITY_PROTOCOL_MAP",
            "PLAINTEXT:SASL_PLAINTEXT,BROKER:PLAINTEXT,CONTROLLER:PLAINTEXT")
        .WithEnvironment("KAFKA_LISTENER_NAME_PLAINTEXT_SASL_ENABLED_MECHANISMS", "PLAIN")
        .WithEnvironment("KAFKA_LISTENER_NAME_PLAINTEXT_PLAIN_SASL_JAAS_CONFIG",
            "org.apache.kafka.common.security.plain.PlainLoginModule required " +
            $"user_{Username}=\"{Password}\";")
        .Build();

    public Task InitializeAsync() => _kafka.StartAsync();

    public async Task DisposeAsync() => await _kafka.DisposeAsync();

    [Fact]
    public async Task Publishes_and_consumes_with_the_configured_login()
    {
        var settings = Settings(Password);
        var config = KafkaClientSettings.CreateProducerConfig(settings);
        config.MessageTimeoutMs = 30_000;
        using var producer = new KafkaProducer(new ProducerBuilder<string, string>(config).Build());
        await producer.PublishAsync("sasl-test", "key", "payload", null, CancellationToken.None);

        using var consumer = new ConsumerBuilder<string, string>(
            KafkaClientSettings.CreateConsumerConfig(settings, "sasl-test-group")).Build();
        consumer.Subscribe("sasl-test");
        var received = consumer.Consume(TimeSpan.FromSeconds(30));
        consumer.Close();

        Assert.NotNull(received);
        Assert.Equal("payload", received.Message.Value);
    }

    [Fact]
    public async Task Wrong_password_is_refused_and_not_logged()
    {
        const string wrongPassword = "wrong-password-8f3a";
        var output = new ConcurrentQueue<string>();
        var config = KafkaClientSettings.CreateProducerConfig(Settings(wrongPassword));
        config.MessageTimeoutMs = 5_000;
        // Without handlers, the client library writes these same lines to stderr.
        using var producer = new ProducerBuilder<string, string>(config)
            .SetLogHandler((_, log) => output.Enqueue(log.Message))
            .SetErrorHandler((_, error) => output.Enqueue(error.ToString()))
            .Build();

        var failure = await Assert.ThrowsAnyAsync<KafkaException>(() =>
            producer.ProduceAsync("sasl-test", new Message<string, string> { Key = "key", Value = "payload" }));
        output.Enqueue(failure.ToString());

        Assert.Contains(output, line => line.Contains("Authentication failed", StringComparison.OrdinalIgnoreCase));
        Assert.All(output, line => Assert.DoesNotContain(wrongPassword, line));
    }

    private IConfiguration Settings(string password) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            // Without the "plaintext://" prefix, which the client refuses on a SASL connection.
            ["Kafka:BootstrapServers"] = new Uri(_kafka.GetBootstrapAddress()).Authority,
            ["Kafka:SecurityProtocol"] = "SASL_PLAINTEXT",
            ["Kafka:SaslMechanism"] = "PLAIN",
            ["Kafka:SaslUsername"] = Username,
            ["Kafka:SaslPassword"] = password,
        }).Build();
}
