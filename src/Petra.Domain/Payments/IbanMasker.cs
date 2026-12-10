namespace Petra.Domain.Payments;

public static class IbanMasker
{
    public static string Mask(string iban)
    {
        if (string.IsNullOrEmpty(iban))
            return string.Empty;

        // Keep the country/check prefix (4) and the last 4. The middle is stars.
        // An IBAN shorter than 9 characters can't be meaningfully masked;
        // return all stars rather than exposing the whole value.
        if (iban.Length <= 8)
            return new string('*', iban.Length);

        return iban[..4] + new string('*', iban.Length - 8) + iban[^4..];
    }
}