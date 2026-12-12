using System.Text.Json;
using MimeduAz.Application.Common.Utilities;
using MimeduAz.Contracts.Ksq;

namespace MimeduAz.Infrastructure.Ai;

/// <summary>
/// Modelin mətn cavabını <see cref="KsqScanResultDto"/>-ya çevirir. Model bəzən JSON-u
/// ```json blokuna salır və ya əvvəlinə izah yazır — ilk "{" ilə son "}" arası götürülür.
/// Massivlər sual sayına gətirilir, tanınmayan hərflər null olur.
/// </summary>
public static class KsqCardResponseParser
{
    /// <summary>JSON tapılmadı və ya oxunmadı — null.</summary>
    public static KsqScanResultDto? TryParse(string? content, int closedCount, int openCount)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        var start = content.IndexOf('{');
        var end = content.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(content[start..(end + 1)]);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            // "-" — şagird boş buraxıb (normaldır, 0 bal); "X" və ya oxunmayan — şübhəli; null — sətir görünmür.
            var raw = KsqScoring.Normalize(ReadArray(root, "cavablar"), closedCount, null)
                .Select(v => v?.Trim().ToUpperInvariant())
                .ToList();

            var bos = new List<int>();
            var unsureFromMarks = new List<int>();
            var cavablar = new List<string?>(closedCount);
            for (var i = 0; i < raw.Count; i++)
            {
                var value = raw[i];
                var letter = KsqScoring.NormalizeLetter(value);
                cavablar.Add(letter);

                if (letter is not null)
                {
                    continue;
                }

                if (value is "-" or "—" or "–" or "BOŞ")
                {
                    bos.Add(i + 1);
                }
                else
                {
                    unsureFromMarks.Add(i + 1);
                }
            }

            // Açıq suallar: müəllimin kartda yazdığı bal (rəqəm). Köhnə mobil versiya üçün mətn sahəsi boş qalır.
            var aciqBal = KsqScoring.Normalize(ReadArray(root, "aciq"), openCount, null)
                .Select(ParseScore)
                .ToList();
            var aciq = Enumerable.Repeat<string?>(null, openCount).ToList();

            var unsure = ReadUnsure(root, closedCount + openCount)
                .Union(unsureFromMarks)
                .Except(bos)
                .OrderBy(n => n)
                .ToList();

            var eminlik = Clean(ReadString(root, "eminlik"), 20);

            var variant = KsqScoring.NormalizeLetter(ReadString(root, "variant"));
            if (variant is not ("A" or "B"))
            {
                variant = null;
            }

            return new KsqScanResultDto(
                Clean(ReadString(root, "ad"), 200),
                variant,
                Clean(ReadString(root, "kod"), 50),
                cavablar,
                aciq,
                unsure,
                Clean(ReadString(root, "qeyd"), 500),
                bos,
                aciqBal,
                eminlik);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static decimal? ParseScore(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return decimal.TryParse(
                   value.Trim().Replace(',', '.'),
                   System.Globalization.NumberStyles.Number,
                   System.Globalization.CultureInfo.InvariantCulture,
                   out var score)
               && score >= 0
            ? score
            : null;
    }

    private static string? ReadString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) ? AsText(value) : null;

    private static IEnumerable<string?> ReadArray(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return Enumerable.Empty<string?>();
        }

        return value.EnumerateArray().Select(AsText).ToList();
    }

    private static List<int> ReadUnsure(JsonElement root, int maxQuestion)
    {
        if (!root.TryGetProperty("unsure", out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return new List<int>();
        }

        return value.EnumerateArray()
            .Select(item => item.ValueKind switch
            {
                JsonValueKind.Number when item.TryGetInt32(out var n) => n,
                JsonValueKind.String when int.TryParse(item.GetString(), out var n) => n,
                _ => 0
            })
            .Where(n => n >= 1 && n <= maxQuestion)
            .Distinct()
            .OrderBy(n => n)
            .ToList();
    }

    private static string? AsText(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.GetRawText(),
        _ => null
    };

    private static string? Clean(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Equals("null", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return trimmed.Length > maxLength ? trimmed[..maxLength] : trimmed;
    }
}
