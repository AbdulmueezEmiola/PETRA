using Confluent.Kafka;
using Microsoft.Extensions.Configuration;

namespace Petra.Infrastructure.Messaging;

/// <summary>
/// Builds every Kafka client's configuration from the <c>Kafka:*</c> settings, so
/// all of them log in the same way. With no security settings, the connection is
/// plain, as the local broker expects.
/// </summary>
public static class KafkaClientSettings
{
    public static ProducerConfig CreateProducerConfig(IConfiguration config) =>
        Apply(new ProducerConfig(), config);

    /// <summary>Offsets are never auto-committed: each host commits once it has processed the message.</summary>
    public static ConsumerConfig CreateConsumerConfig(IConfiguration config, string groupId) =>
        Apply(new ConsumerConfig
        {
            GroupId = groupId,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
        }, config);

    private static T Apply<T>(T client, IConfiguration config) where T : ClientConfig
    {
        client.BootstrapServers = config["Kafka:BootstrapServers"];

        // Kafka's own property names and values (SASL_SSL, PLAIN), so the same
        // values work for the Python agent. The client rejects invalid ones when built.
        SetIfPresent("security.protocol", "Kafka:SecurityProtocol");
        SetIfPresent("sasl.mechanism", "Kafka:SaslMechanism");
        SetIfPresent("sasl.username", "Kafka:SaslUsername");
        SetIfPresent("sasl.password", "Kafka:SaslPassword");
        return client;

        void SetIfPresent(string property, string setting)
        {
            if (config[setting] is { Length: > 0 } value) client.Set(property, value);
        }
    }
}
