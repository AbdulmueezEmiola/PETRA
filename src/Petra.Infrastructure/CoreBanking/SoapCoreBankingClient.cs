using System.Net.Http;
using System.Xml.Linq;

namespace Petra.Infrastructure.CoreBanking;

public sealed class SoapCoreBankingClient(HttpClient http) : ICoreBankingClient
{
    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace Ns = "urn:petra:corebanking:v1";

    public async Task<CoreBankingPostResponse> PostAsync(
        CoreBankingPostRequest request, CancellationToken ct)
    {
        var envelope = new XDocument(
            new XElement(Soap + "Envelope",
                new XElement(Soap + "Body",
                    new XElement(Ns + "PostPayment",
                        new XElement(Ns + "PaymentId", request.PaymentId),
                        new XElement(Ns + "EndToEndId", request.EndToEndId),
                        new XElement(Ns + "Amount", request.Amount.ToString("F2")),
                        new XElement(Ns + "Currency", request.Currency),
                        new XElement(Ns + "IdempotencyKey", request.IdempotencyKey)))));

        using var content = new StringContent(
            envelope.ToString(), System.Text.Encoding.UTF8, "text/xml");

        using var response = await http.PostAsync("/soap", content, ct);
        response.EnsureSuccessStatusCode();

        var responseBody = await response.Content.ReadAsStringAsync(ct);
        var responseDoc = XDocument.Parse(responseBody);
        var posted = (string)responseDoc.Descendants(Ns + "Posted").Single();
        var postedAt = (string)responseDoc.Descendants(Ns + "PostedAt").Single();

        return new CoreBankingPostResponse(
            Posted: bool.Parse(posted),
            PostedAt: DateTimeOffset.Parse(postedAt));
    }
}