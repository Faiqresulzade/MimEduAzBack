namespace MimeduAz.Application.Common.Utilities;

public static class PhoneNumbers
{
    /// <summary>
    /// "050 123 45 67", "994501234567", "+994 50 ..." → "+994501234567". Xarici nömrə "+" ilə yazılmalıdır.
    /// Nömrəyə oxşamırsa null.
    /// </summary>
    public static string? Normalize(string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Any(c => !char.IsAsciiDigit(c) && c is not (' ' or '-' or '(' or ')' or '+' or '.')))
        {
            return null;
        }

        var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
        if (digits.StartsWith("00", StringComparison.Ordinal))
        {
            digits = digits[2..];
            text = "+" + digits;
        }

        var foreign = text.StartsWith('+') && !digits.StartsWith("994", StringComparison.Ordinal);
        if (foreign)
        {
            return digits.Length is >= 8 and <= 15 ? "+" + digits : null;
        }

        var local = digits switch
        {
            { Length: 12 } when digits.StartsWith("994", StringComparison.Ordinal) => digits[3..],
            { Length: 10 } when digits[0] == '0' => digits[1..],
            { Length: 9 } => digits,
            _ => null
        };

        return local is null || local[0] == '0' || local.Distinct().Count() < 3 ? null : "+994" + local;
    }
}
