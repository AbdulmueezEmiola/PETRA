using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Petra.Infrastructure.Persistence;

namespace Petra.UnitTests.Persistence;

public class PetraDbContextSetupTests
{
    [Fact]
    public void Registers_context_with_configured_connection_and_retries_enabled()
    {
        const string connectionString = "Server=example;Database=Petra";
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Petra"] = connectionString,
            })
            .Build();

        using var provider = new ServiceCollection()
            .AddPetraDbContext(config)
            .BuildServiceProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetraDbContext>();

        Assert.Equal("example", db.Database.GetDbConnection().DataSource);
        Assert.Equal("Petra", db.Database.GetDbConnection().Database);
        Assert.True(db.Database.CreateExecutionStrategy().RetriesOnFailure);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Missing_connection_string_fails_at_registration(string? connectionString)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Petra"] = connectionString,
            })
            .Build();

        var ex = Assert.Throws<InvalidOperationException>(
            () => new ServiceCollection().AddPetraDbContext(config));

        Assert.Contains("ConnectionStrings:Petra", ex.Message);
    }
}
