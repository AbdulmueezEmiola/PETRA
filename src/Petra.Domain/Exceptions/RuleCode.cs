namespace Petra.Domain.Exceptions;

public static class RuleCode
{
    public const string IbanChecksum = "IBAN_CHECKSUM";
    public const string Duplicate = "DUPLICATE";
    public const string ValueDate = "VALUE_DATE";
    public const string AmountLimit = "AMOUNT_LIMIT";
    public const string Currency = "CURRENCY";
    public const string ReconMismatch = "RECON_MISMATCH";
}