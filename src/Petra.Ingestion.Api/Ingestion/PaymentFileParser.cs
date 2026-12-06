using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Petra.Contracts.Payments;

namespace Petra.Ingestion.Api.Ingestion;

public sealed record ParseResult(PaymentFileDto? File, IReadOnlyList<string> Errors);

public sealed class PaymentFileParser
{
    private readonly XmlSchemaSet _schemas;

    public PaymentFileParser()
    {
        _schemas = new XmlSchemaSet();
        var xsdPath = Path.Combine(AppContext.BaseDirectory, "contracts", "payment-file-v1.xsd");
        if (!File.Exists(xsdPath))
        {
            throw new FileNotFoundException(
                $"Payment file XSD not found at '{xsdPath}'. " +
                "Ensure 'contracts/payment-file-v1.xsd' is copied to the output directory.",
                xsdPath);
        }
        _schemas.Add("urn:petra:payments:v1", xsdPath);
        _schemas.Compile();
    }

    public ParseResult Parse(Stream content)
    {
        var errors = new List<string>();
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            ValidationType = ValidationType.Schema,
            Schemas = _schemas,
            MaxCharactersInDocument = 10_000_000,
            MaxCharactersFromEntities = 1024
        };
        settings.ValidationEventHandler += (_, e) => errors.Add($"{e.Severity}: {e.Message}");

        XDocument doc;
        try
        {
            using var reader = XmlReader.Create(content, settings);
            doc = XDocument.Load(reader);
        }
        catch (XmlException ex)
        {
            return new ParseResult(null, [$"Malformed XML: {ex.Message}"]);
        }



        if (errors.Count > 0)
            return new ParseResult(null, errors);

        var root = doc.Root!;
        if (root.Name != XName.Get("PaymentFile", "urn:petra:payments:v1"))
        {
            errors.Add($"Root element must be PaymentFile in namespace urn:petra:payments:v1, got {root.Name}.");
            return new ParseResult(null, errors);
        }

        var ns = root.Name.Namespace;
        var payments = root.Elements(ns + "Payment")
            .Select(p =>
            {
                var amountEl = p.Element(ns + "Amount")!;
                return new PaymentDto(
                    EndToEndId: (string)p.Element(ns + "EndToEndId")!,
                    DebtorIban: (string)p.Element(ns + "DebtorIban")!,
                    CreditorIban: (string)p.Element(ns + "CreditorIban")!,
                    Amount: decimal.Parse((string)amountEl, CultureInfo.InvariantCulture),
                    Currency: (string)amountEl.Attribute("currency")!,
                    ValueDate: DateOnly.ParseExact((string)p.Element(ns + "ValueDate")!,
                        "yyyy-MM-dd", CultureInfo.InvariantCulture));
            })
            .ToList();

        var file = new PaymentFileDto(
            FileId: (string)root.Attribute("fileId")!,
            ClientId: (string)root.Attribute("clientId")!,
            Payments: payments);

        return new ParseResult(file, []);
    }
}