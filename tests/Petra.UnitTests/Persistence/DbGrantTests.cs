using Petra.DbGrants;

namespace Petra.UnitTests.Persistence;

public class DbGrantTests
{
    private static readonly Guid Id = Guid.Parse("7b7d8a5e-1f0c-4a4b-9d3e-2f1a0b9c8d7e");

    [Fact]
    public void Parses_each_grant()
    {
        Assert.Equal(
            [new DbGrant("id-petra-mcp", Id, DbAccess.Read), new DbGrant("id-petra-agent", Id, DbAccess.ReadWrite)],
            DbGrant.ParseAll($"id-petra-mcp={Id}:read; id-petra-agent={Id}:readwrite;"));
    }

    [Theory]
    [InlineData("mcp")]
    [InlineData("mcp=not-a-guid:read")]
    [InlineData("mcp=7b7d8a5e-1f0c-4a4b-9d3e-2f1a0b9c8d7e")]
    [InlineData("mcp=7b7d8a5e-1f0c-4a4b-9d3e-2f1a0b9c8d7e:owner")]
    [InlineData("=7b7d8a5e-1f0c-4a4b-9d3e-2f1a0b9c8d7e:read")]
    public void Rejects_anything_else(string value) =>
        Assert.Throws<FormatException>(() => DbGrant.ParseAll(value));
}
