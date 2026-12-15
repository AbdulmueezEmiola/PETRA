using System.Diagnostics;
using System.Text;
using Confluent.Kafka;
using Petra.Contracts.Telemetry;

namespace Petra.Infrastructure.Messaging;

public static class KafkaTraceContext
{
    public const string HeaderKey = "traceparent";

    public static Activity? StartConsumerActivity(string topic, Headers? headers)
    {
        var parentContext = default(ActivityContext);
        if (headers is not null && headers.TryGetLastBytes(HeaderKey, out var bytes))
        {
            ActivityContext.TryParse(Encoding.UTF8.GetString(bytes), null, out parentContext);
        }

        return PetraActivitySource.Instance.StartActivity(
            $"consume.{topic}", ActivityKind.Consumer, parentContext);
    }
}
