using System.Collections.Concurrent;
using System.Xml.Linq;
using Petra.Infrastructure;
using Petra.Infrastructure.Telemetry;

ProcessExit.OnUnhandledException();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddPetraTelemetry(builder.Configuration, "petra-corebanking-mock");

var app = builder.Build();

app.MapGet("/health", () => Results.Ok());

// In-memory idempotency store: idempotencyKey -> postedAt
var posted = new ConcurrentDictionary<string, DateTimeOffset>();

app.MapPost("/soap", async (HttpContext ctx) =>
{
    XNamespace soap = "http://schemas.xmlsoap.org/soap/envelope/";
    XNamespace ns = "urn:petra:corebanking:v1";

    using var reader = new StreamReader(ctx.Request.Body);
    var body = await reader.ReadToEndAsync();

    XDocument doc;
    try
    {
        doc = XDocument.Parse(body);
    }
    catch (Exception ex)
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        await ctx.Response.WriteAsync($"Malformed XML: {ex.Message}");
        return;
    }

    var request = doc.Descendants(ns + "PostPayment").FirstOrDefault();
    if (request is null)
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        await ctx.Response.WriteAsync("PostPayment element not found.");
        return;
    }

    var paymentId = (string?)request.Element(ns + "PaymentId");
    var endToEndId = (string?)request.Element(ns + "EndToEndId");
    var amount = (string?)request.Element(ns + "Amount");
    var currency = (string?)request.Element(ns + "Currency");
    var idempotencyKey = (string?)request.Element(ns + "IdempotencyKey");

    if (paymentId is null || endToEndId is null || amount is null
        || currency is null || idempotencyKey is null)
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        await ctx.Response.WriteAsync("Missing required field in PostPayment.");
        return;
    }

    // Idempotent post: the first call records the key; a retry with the same key is a no-op.
    var postedAt = posted.GetOrAdd(idempotencyKey, _ => DateTimeOffset.UtcNow);

    var response = new XDocument(
        new XElement(soap + "Envelope",
            new XAttribute(XNamespace.Xmlns + "soap", soap),
            new XElement(soap + "Body",
                new XElement(ns + "PostPaymentResponse",
                    new XAttribute("xmlns", ns),
                    new XElement(ns + "Posted", "true"),
                    new XElement(ns + "PostedAt", postedAt.ToString("O")),
                    new XElement(ns + "PaymentId", paymentId),
                    new XElement(ns + "EndToEndId", endToEndId)))));

    ctx.Response.ContentType = "text/xml";
    await ctx.Response.WriteAsync(response.ToString());
});

app.Run();

public partial class Program;