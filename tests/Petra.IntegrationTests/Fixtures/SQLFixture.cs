using Testcontainers.MsSql;
using Xunit;

namespace Petra.IntegrationTests.Fixtures;

public sealed class SQLFixture : IAsyncLifetime
{
    public MsSqlContainer Sql { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")
            .Build();

        await Sql.StartAsync();
    }

    public async Task DisposeAsync()
    {
        await Sql.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class SQLCollection : ICollectionFixture<SQLFixture>
{
    public const string Name = "SQL";
}