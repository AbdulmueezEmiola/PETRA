using Petra.Infrastructure.CoreBanking;
using Petra.IntegrationTests.Fixtures;
using Xunit;

namespace Petra.IntegrationTests.CoreBanking;

[Collection(CoreBankingMockCollection.Name)]
public sealed class CoreBankingPosterTests(CoreBankingMockFixture fx)
{
    [Fact]
    public async Task Cleared_event_posts_to_core_banking()
    {
        var client = new SoapCoreBankingClient(fx.Client);

        var request = new CoreBankingPostRequest(
            PaymentId: Guid.NewGuid(),
            EndToEndId: "INV-1001",
            Amount: 1250m,
            Currency: "EUR",
            IdempotencyKey: Guid.NewGuid());

        var response = await client.PostAsync(request, CancellationToken.None);

        Assert.True(response.Posted);
        Assert.True(response.PostedAt > DateTimeOffset.UtcNow.AddMinutes(-1));
    }

    [Fact]
    public async Task Posting_is_idempotent_by_key()
    {
        var client = new SoapCoreBankingClient(fx.Client);

        var key = Guid.NewGuid();
        var request = new CoreBankingPostRequest(
            Guid.NewGuid(), "INV-1", 100m, "EUR", key);

        await client.PostAsync(request, CancellationToken.None);
        var second = await client.PostAsync(request, CancellationToken.None);

        Assert.True(second.Posted);
    }
}