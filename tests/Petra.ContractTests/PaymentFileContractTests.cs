using Petra.Ingestion.Api.Ingestion;

namespace Petra.ContractTests;

// Distinct from Petra.UnitTests' PaymentFileParserTests, which exercises the
// parser's validation logic against hand-written fixtures. This project's one
// job is narrower: every file actually committed under contracts/samples/
// must still conform to contracts/payment-file-v1.xsd. That's a contract
// test, not a unit test - it catches schema/sample drift, not parser bugs.
// This is also the thing the Jenkins pipeline stage runs, as a tool distinct
// from the Azure Pipelines unit-test stage.
public sealed class PaymentFileContractTests
{
    public static IEnumerable<object[]> SampleFiles =>
        Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "contracts", "samples"), "*.xml")
            .Select(path => new object[] { path });

    [Theory]
    [MemberData(nameof(SampleFiles))]
    public void Sample_file_conforms_to_schema(string path)
    {
        using var stream = File.OpenRead(path);
        var result = new PaymentFileParser().Parse(stream);

        Assert.True(result.Errors.Count == 0,
            $"{Path.GetFileName(path)} failed schema validation: {string.Join("; ", result.Errors)}");
        Assert.NotNull(result.File);
    }

    [Fact]
    public void At_least_one_sample_file_exists()
    {
        // A guard against the contract test suite silently validating
        // nothing if contracts/samples/ ever fails to copy to the output
        // directory - SampleFiles would be empty and every [Theory] run
        // above would report a trivial pass.
        Assert.NotEmpty(SampleFiles);
    }
}
