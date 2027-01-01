using Confluent.Kafka;
using Microsoft.Extensions.Configuration;
using Petra.Infrastructure.Messaging;

namespace Petra.UnitTests.Messaging;

public class KafkaClientSettingsTests
{
    private static readonly string[] SecurityProperties =
        ["security.protocol", "sasl.mechanism", "sasl.username", "sasl.password"];

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Without_security_settings_the_connection_is_plain(string? unset)
    {
        foreach (var client in BuildBoth(unset, unset, unset, unset))
        {
            Assert.Equal("broker:9092", client.BootstrapServers);
            Assert.All(SecurityProperties, p => Assert.DoesNotContain(client, kv => kv.Key == p));
        }
    }

    [Fact]
    public void Security_settings_reach_producers_and_consumers()
    {
        foreach (var client in BuildBoth("SASL_SSL", "PLAIN", "$ConnectionString", "Endpoint=sb://x/;Key=a=b="))
        {
            Assert.Equal("broker:9092", client.BootstrapServers);
            Assert.Equal(
                ["SASL_SSL", "PLAIN", "$ConnectionString", "Endpoint=sb://x/;Key=a=b="],
                SecurityProperties.Select(client.Get));
        }
    }

    [Fact]
    public void Consumers_keep_their_group_and_manual_commits()
    {
        var consumer = KafkaClientSettings.CreateConsumerConfig(Settings(null, null, null, null), "petra-rules");

        Assert.Equal("petra-rules", consumer.GroupId);
        Assert.Equal(AutoOffsetReset.Earliest, consumer.AutoOffsetReset);
        Assert.False(consumer.EnableAutoCommit);
    }

    private static ClientConfig[] BuildBoth(string? protocol, string? mechanism, string? username, string? password)
    {
        var settings = Settings(protocol, mechanism, username, password);
        return
        [
            KafkaClientSettings.CreateProducerConfig(settings),
            KafkaClientSettings.CreateConsumerConfig(settings, "group"),
        ];
    }

    private static IConfiguration Settings(string? protocol, string? mechanism, string? username, string? password) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Kafka:BootstrapServers"] = "broker:9092",
            ["Kafka:SecurityProtocol"] = protocol,
            ["Kafka:SaslMechanism"] = mechanism,
            ["Kafka:SaslUsername"] = username,
            ["Kafka:SaslPassword"] = password,
        }).Build();
}
