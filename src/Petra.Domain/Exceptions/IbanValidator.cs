namespace Petra.Domain.Exceptions;

public static class IbanValidator
{
    public static bool IsValidChecksum(string iban)
    {
        if (string.IsNullOrWhiteSpace(iban) || iban.Length < 4)
            return false;

        // Move first 4 chars to the end
        var rearranged = iban[4..] + iban[..4];

        // Convert letters to numbers: A=10, B=11, ..., Z=35
        var numeric = new System.Text.StringBuilder(rearranged.Length * 2);
        foreach (var c in rearranged)
        {
            if (char.IsAsciiDigit(c))
                numeric.Append(c);
            else if (char.IsAsciiLetterUpper(c))
                numeric.Append(c - 'A' + 10);
            else
                return false; // unexpected character
        }

        // Compute mod 97 without overflowing
        var remainder = 0;
        foreach (var d in numeric.ToString())
        {
            remainder = (remainder * 10 + (d - '0')) % 97;
        }
        return remainder == 1;
    }
}
