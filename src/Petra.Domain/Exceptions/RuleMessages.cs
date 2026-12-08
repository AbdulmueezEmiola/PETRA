namespace Petra.Domain.Exceptions;

public static class RuleMessages
{
    public static string IbanChecksum(string iban) =>
        $"IBAN check digit is invalid for '{Mask(iban)}'.";
    public static string Duplicate(string endToEndId) =>
        $"A matching payment for EndToEndId '{endToEndId}' was already received within 7 days.";
    public static string ValueDate(DateOnly valueDate, DateOnly today) =>
        $"ValueDate {valueDate:yyyy-MM-dd} is outside the allowed window (today {today:yyyy-MM-dd}, max 30 days ahead, no past dates).";
    public static string AmountLimit(decimal amount, decimal limit) =>
        $"Amount {amount:F2} exceeds the client limit of {limit:F2}.";
    public static string Currency(string currency) =>
        $"Currency '{currency}' is not allowed for this client.";
    public static string ReconMismatch(string endToEndId) =>
        $"No expected payment found for EndToEndId '{endToEndId}', or the amount does not match.";

    private static string Mask(string iban) =>
        iban.Length <= 4 ? "****" : iban[..4] + new string('*', iban.Length - 4);
}