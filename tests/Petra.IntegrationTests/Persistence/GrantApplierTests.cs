using Microsoft.Data.SqlClient;
using Petra.DbGrants;
using Petra.IntegrationTests.Fixtures;

namespace Petra.IntegrationTests.Persistence;

[Collection(SQLCollection.Name)]
public sealed class GrantApplierTests(SQLFixture fx) : IAsyncLifetime
{
    private readonly string _database = $"grants_{Guid.NewGuid():N}";
    private SqlConnection _connection = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqlConnection(fx.Sql.GetConnectionString());
        await _connection.OpenAsync();
        await ExecuteAsync($"CREATE DATABASE {_database}");
        await _connection.ChangeDatabaseAsync(_database);
        await ExecuteAsync("CREATE TABLE Items (Id int); INSERT Items VALUES (1)");
    }

    public async Task DisposeAsync()
    {
        await _connection.ChangeDatabaseAsync("master");
        await ExecuteAsync($"DROP DATABASE {_database}");
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task Applying_twice_leaves_a_reader_read_only_and_a_writer_able_to_write()
    {
        var reader = new DbGrant("id-reader", Guid.NewGuid(), DbAccess.Read);
        var writer = new DbGrant("id-writer", Guid.NewGuid(), DbAccess.ReadWrite);

        for (var run = 0; run < 2; run++)
        {
            await GrantApplier.ApplyAsync(_connection, reader);
            await GrantApplier.ApplyAsync(_connection, writer);
        }

        await ExecuteAsAsync("id-reader", "SELECT Id FROM Items");
        await ExecuteAsAsync("id-writer", "UPDATE Items SET Id = 2");
        await AssertCannotWriteAsync("id-reader");
    }

    [Fact]
    public async Task Reducing_a_grant_to_read_removes_write_access()
    {
        var grant = new DbGrant("id-app", Guid.NewGuid(), DbAccess.ReadWrite);
        await GrantApplier.ApplyAsync(_connection, grant);
        await GrantApplier.ApplyAsync(_connection, grant with { Access = DbAccess.Read });

        await ExecuteAsAsync("id-app", "SELECT Id FROM Items");
        await AssertCannotWriteAsync("id-app");
    }

    private async Task AssertCannotWriteAsync(string user)
    {
        const int permissionDenied = 229;
        var ex = await Assert.ThrowsAsync<SqlException>(() => ExecuteAsAsync(user, "UPDATE Items SET Id = 3"));
        Assert.Equal(permissionDenied, ex.Number);
        await ExecuteAsync("IF USER_NAME() <> 'dbo' REVERT");
    }

    private Task ExecuteAsAsync(string user, string sql) =>
        ExecuteAsync($"EXECUTE AS USER = '{user}'; {sql}; REVERT");

    private async Task ExecuteAsync(string sql)
    {
        await using var command = new SqlCommand(sql, _connection);
        await command.ExecuteNonQueryAsync();
    }
}
