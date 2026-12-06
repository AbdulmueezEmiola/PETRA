using Petra.Ingestion.Api.Ingestion;

namespace Petra.UnitTests.Ingestion;

public sealed class PaymentFileParserTests
{
    [Fact]
    public void Parse_demo_file_returns_three_payments()
    {
        using var stream = File.OpenRead("contracts/samples/demo.xml");
        var result = new PaymentFileParser().Parse(stream);

        Assert.Empty(result.Errors);
        Assert.NotNull(result.File);
        Assert.Equal("F-0001", result.File!.FileId);
        Assert.Equal("ACME", result.File.ClientId);
        Assert.Equal(3, result.File.Payments.Count);
    }

    [Fact]
    public void Parse_lowercase_iban_returns_schema_error()
    {
        const string xml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <PaymentFile xmlns="urn:petra:payments:v1" fileId="F-9999" clientId="ACME">
              <Payment>
                <EndToEndId>INV-1</EndToEndId>
                <DebtorIban>GB82WEST12345698765432</DebtorIban>
                <CreditorIban>de89370400440532013000</CreditorIban>
                <Amount currency="EUR">10.00</Amount>
                <ValueDate>2027-01-15</ValueDate>
              </Payment>
            </PaymentFile>
            """;
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
        var result = new PaymentFileParser().Parse(stream);

        Assert.NotEmpty(result.Errors);
        Assert.Contains(result.Errors, e => e.Contains("Iban", StringComparison.OrdinalIgnoreCase)
                                            || e.Contains("pattern", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Parse_malformed_xml_returns_error()
    {
        const string xml = "<?xml version=\"1.0\"?><PaymentFile>";
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
        var result = new PaymentFileParser().Parse(stream);

        Assert.NotEmpty(result.Errors);
        Assert.Contains(result.Errors, e => e.Contains("Malformed", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_missing_file_id_returns_error()
    {
        const string xml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <PaymentFile xmlns="urn:petra:payments:v1" clientId="ACME">
              <Payment>
                <EndToEndId>INV-1</EndToEndId>
                <DebtorIban>GB82WEST12345698765432</DebtorIban>
                <CreditorIban>DE89370400440532013000</CreditorIban>
                <Amount currency="EUR">10.00</Amount>
                <ValueDate>2027-01-15</ValueDate>
              </Payment>
            </PaymentFile>
            """;
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
        var result = new PaymentFileParser().Parse(stream);

        Assert.NotEmpty(result.Errors);
        Assert.Contains(result.Errors, e => e.Contains("fileId", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_invalid_currency_returns_error()
    {
        const string xml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <PaymentFile xmlns="urn:petra:payments:v1" fileId="F-9999" clientId="ACME">
              <Payment>
                <EndToEndId>INV-1</EndToEndId>
                <DebtorIban>GB82WEST12345698765432</DebtorIban>
                <CreditorIban>DE89370400440532013000</CreditorIban>
                <Amount currency="abc">10.00</Amount>
                <ValueDate>2027-01-15</ValueDate>
              </Payment>
            </PaymentFile>
            """;
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
        var result = new PaymentFileParser().Parse(stream);

        Assert.NotEmpty(result.Errors);
    }

    [Fact]
    public void Parse_invalid_iban_pattern_returns_error()
    {
        const string xml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <PaymentFile xmlns="urn:petra:payments:v1" fileId="F-9999" clientId="ACME">
              <Payment>
                <EndToEndId>INV-1</EndToEndId>
                <DebtorIban>gb82wester12345698765432</DebtorIban>
                <CreditorIban>DE89370400440532013000</CreditorIban>
                <Amount currency="EUR">10.00</Amount>
                <ValueDate>2027-01-15</ValueDate>
              </Payment>
            </PaymentFile>
            """;
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
        var result = new PaymentFileParser().Parse(stream);

        Assert.NotEmpty(result.Errors);
        Assert.Contains(result.Errors, e => e.Contains("Iban", StringComparison.OrdinalIgnoreCase)
                                            || e.Contains("pattern", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Parse_invalid_amount_returns_error()
    {
        const string xml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <PaymentFile xmlns="urn:petra:payments:v1" fileId="F-9999" clientId="ACME">
              <Payment>
                <EndToEndId>INV-1</EndToEndId>
                <DebtorIban>GB82WEST12345698765432</DebtorIban>
                <CreditorIban>DE89370400440532013000</CreditorIban>
                <Amount currency="EUR">-10.00</Amount>
                <ValueDate>2027-01-15</ValueDate>
              </Payment>
            </PaymentFile>
            """;
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
        var result = new PaymentFileParser().Parse(stream);

        Assert.NotEmpty(result.Errors);
    }

    [Fact]
    public void Parse_invalid_date_format_returns_error()
    {
        const string xml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <PaymentFile xmlns="urn:petra:payments:v1" fileId="F-9999" clientId="ACME">
              <Payment>
                <EndToEndId>INV-1</EndToEndId>
                <DebtorIban>GB82WEST12345698765432</DebtorIban>
                <CreditorIban>DE89370400440532013000</CreditorIban>
                <Amount currency="EUR">10.00</Amount>
                <ValueDate>not-a-date</ValueDate>
              </Payment>
            </PaymentFile>
            """;
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
        var result = new PaymentFileParser().Parse(stream);

        Assert.NotEmpty(result.Errors);
    }

    [Fact]
    public void Parse_successful_with_uppercase_iban()
    {
        const string xml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <PaymentFile xmlns="urn:petra:payments:v1" fileId="F-9999" clientId="ACME">
              <Payment>
                <EndToEndId>INV-1</EndToEndId>
                <DebtorIban>GB82WEST12345698765432</DebtorIban>
                <CreditorIban>DE89370400440532013000</CreditorIban>
                <Amount currency="EUR">10.00</Amount>
                <ValueDate>2027-01-15</ValueDate>
              </Payment>
            </PaymentFile>
            """;
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
        var result = new PaymentFileParser().Parse(stream);

        Assert.Empty(result.Errors);
        Assert.NotNull(result.File);
        Assert.Equal("F-9999", result.File.FileId);
        Assert.Equal("ACME", result.File.ClientId);
        Assert.Single(result.File.Payments);
    }

    [Fact]
    public void Parse_empty_payment_list_returns_schema_error()
    {
        const string xml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <PaymentFile xmlns="urn:petra:payments:v1" fileId="F-9999" clientId="ACME">
            </PaymentFile>
            """;
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml));
        var result = new PaymentFileParser().Parse(stream);

        Assert.NotEmpty(result.Errors);
        Assert.Contains(result.Errors, e => e.Contains("Payment", StringComparison.Ordinal));
    }
}