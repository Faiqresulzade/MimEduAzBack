using System.Globalization;

namespace MimeduAz.Application.Services;

/// <summary>Adları insan kimi sıralayır: «2. Dərs» «10. Dərs»dən əvvəl gəlir.</summary>
public sealed class NaturalNameComparer : IComparer<string>
{
    public static readonly NaturalNameComparer Instance = new();
    private static readonly CompareInfo Az = new CultureInfo("az-Latn-AZ").CompareInfo;

    public int Compare(string? x, string? y)
    {
        x ??= string.Empty;
        y ??= string.Empty;
        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            var (a, b) = (Chunk(x, ref i), Chunk(y, ref j));
            int result;
            if (char.IsAsciiDigit(a[0]) && char.IsAsciiDigit(b[0]))
            {
                var (n, m) = (a.TrimStart('0'), b.TrimStart('0'));
                result = n.Length != m.Length ? n.Length.CompareTo(m.Length) : string.CompareOrdinal(n, m);
            }
            else
            {
                result = Az.Compare(a, b, CompareOptions.IgnoreCase);
            }
            if (result != 0) return result;
        }
        return (x.Length - i).CompareTo(y.Length - j);
    }

    private static string Chunk(string s, ref int pos)
    {
        var start = pos;
        var digit = char.IsAsciiDigit(s[pos]);
        while (pos < s.Length && char.IsAsciiDigit(s[pos]) == digit) pos++;
        return s[start..pos];
    }
}
