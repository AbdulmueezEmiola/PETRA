using Microsoft.Data.SqlClient;
using Petra.DbGrants;

// Runs after the migrations, in the same image (deploy/docker/migrate.sh).
// Without DB_GRANTS, as in kind, there is nothing to do: every service there
// logs in as sa.
if (Environment.GetEnvironmentVariable("DB_GRANTS") is not { Length: > 0 } value)
{
    Console.WriteLine("DB_GRANTS is not set; no database grants to apply.");
    return;
}

// Caught rather than left to crash: an unhandled exception in a container's main
// process hangs instead of exiting (see Petra.Infrastructure/ProcessExit.cs),
// and the pipeline would wait for the job's full time limit.
try
{
    var grants = DbGrant.ParseAll(value);

    await using var connection = new SqlConnection(
        Environment.GetEnvironmentVariable("ConnectionStrings__Petra")
        ?? throw new InvalidOperationException("ConnectionStrings__Petra is not set."));
    await connection.OpenAsync();

    foreach (var grant in grants)
    {
        await GrantApplier.ApplyAsync(connection, grant);
        Console.WriteLine($"Granted {grant.Access} to {grant.UserName}.");
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Database grants failed. {ex}");
    Environment.ExitCode = 1;
}
