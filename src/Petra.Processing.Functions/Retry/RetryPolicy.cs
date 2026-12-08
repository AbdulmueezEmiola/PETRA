using Confluent.Kafka;
using Microsoft.Azure.Cosmos;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Petra.Processing.Functions.Retry;

public sealed class RetryPolicy(
    int maxAttempts = 3,
    TimeSpan? baseDelay = null)
{
    private readonly TimeSpan _baseDelay = baseDelay ?? TimeSpan.FromSeconds(1);

    public int MaxAttempts => maxAttempts;

    public bool IsPermanent(Exception ex) => ex switch
    {
        InvalidOperationException => true,
        ArgumentException => true,
        FormatException => true,
        _ => false,
    };

    public bool IsTransient(Exception ex) => ex switch
    {
        SqlException => true,
        DbUpdateException => true,
        KafkaException => true,
        CosmosException { StatusCode: var s } when (int)s is 429 or 503 => true,
        _ => false,
    };

    public TimeSpan DelayFor(int attempt) =>
        TimeSpan.FromMilliseconds(_baseDelay.TotalMilliseconds * Math.Pow(2, attempt - 1));
}