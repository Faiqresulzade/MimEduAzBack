using System.Globalization;
using System.Text.RegularExpressions;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

/// <summary>
/// Kodlaşdırılan açıq cavabların oxunması və yoxlanması. Yazılış fərqi (boşluq, vergül, böyük hərf)
/// səhv sayılmır, natamam cavab 0 baldır. Saytda eyni qaydalar: <c>src/lib/openAnswer.ts</c>.
/// </summary>
public static partial class OpenAnswer
{
    public const int MaxLength = 200;
    public const int MaxHintLength = 100;
    /// <summary>Şagirdin yazılı cavabı.</summary>
    public const int MaxWrittenLength = 4000;
    /// <summary>Yazılı sualın nümunə cavabı.</summary>
    public const int MaxSampleLength = 2000;

    public static bool IsCorrect(ExamQuestion question, int? selectedIndex, string? text)
    {
        if (question.Kind == ExamQuestionKind.Closed)
        {
            return selectedIndex is not null && selectedIndex == question.CorrectOptionIndex;
        }

        return Same(question.Kind, question.CorrectAnswer, text, question.OrderMatters);
    }

    /// <summary>İki yazılış eyni cavabdırmı. Oxunmayan cavab heç nə ilə eyni deyil.</summary>
    public static bool Same(ExamQuestionKind kind, string? expected, string? actual, bool orderMatters)
    {
        switch (kind)
        {
            case ExamQuestionKind.Number:
                return Number(expected) is { } a && Number(actual) is { } b && a.Top * b.Bottom == b.Top * a.Bottom;
            case ExamQuestionKind.Choice:
                var x = Choice(expected);
                var y = Choice(actual);
                if (x.Count == 0 || y.Count == 0) return false;
                return orderMatters ? x.SequenceEqual(y) : x.ToHashSet().SetEquals(y);
            case ExamQuestionKind.Match:
                var left = Match(expected);
                var right = Match(actual);
                return left.Count > 0 && left.Count == right.Count
                    && left.All(pair => right.TryGetValue(pair.Key, out var values) && pair.Value.SetEquals(values));
            default:
                return false;
        }
    }

    /// <summary>Müəllimin yazdığı düzgün cavab bu tipə uyğundurmu. null — uyğundur, yoxsa izah.</summary>
    public static string? Error(ExamQuestionKind kind, string? answer)
    {
        if (string.IsNullOrWhiteSpace(answer)) return "Düzgün cavabı yazın.";
        if (answer.Trim().Length > MaxLength) return "Düzgün cavab çox uzundur.";
        return kind switch
        {
            ExamQuestionKind.Number when Number(answer) is null => "Məsələnin cavabı bir ədəd olmalıdır, məsələn: 12,5.",
            ExamQuestionKind.Choice when Choice(answer).Count == 0 => "Seçim cavabını belə yazın: 1,2,4.",
            ExamQuestionKind.Match when Match(answer) is var pairs && (pairs.Count == 0 || pairs.Values.Any(v => v.Count == 0))
                => "Uyğunluq cavabını belə yazın: 1-a,c; 2-b; 3-d.",
            _ => null
        };
    }

    /// <summary>Şagirdə göstərilən nümunə: müəllimin yazdığı, yoxdursa tipin hazır nümunəsi — düzgün cavabın özü deyil.</summary>
    public static string Hint(ExamQuestion question)
    {
        if (question.Kind == ExamQuestionKind.Written) return "cavabınızı sözlə";
        if (!string.IsNullOrWhiteSpace(question.AnswerHint)) return question.AnswerHint;

        var letters = question.Kind == ExamQuestionKind.Choice && Choice(question.CorrectAnswer).Any(x => char.IsLetter(x[0]));
        string[] samples = question.Kind switch
        {
            ExamQuestionKind.Number => ["12,5", "0,25"],
            ExamQuestionKind.Choice when question.OrderMatters => letters ? ["b,a,c", "c,a,b"] : ["2,1,3", "3,1,2"],
            ExamQuestionKind.Choice => letters ? ["a,c,d", "b,c,e"] : ["1,3,5", "2,3,4"],
            _ => ["1-a,c; 2-b; 3-d", "1-b; 2-a,d; 3-c"]
        };
        return samples.First(sample => !Same(question.Kind, question.CorrectAnswer, sample, question.OrderMatters));
    }

    /// <summary>Uyğunluqda şagirdə hər sol bənd üçün ayrıca xana verilir: 1, 2, 3.</summary>
    public static IReadOnlyList<string> MatchKeys(ExamQuestion question) =>
        question.Kind == ExamQuestionKind.Match ? Match(question.CorrectAnswer).Keys.ToList() : Array.Empty<string>();

    /// <summary>Cavabsız sayılan yazı null olur.</summary>
    public static string? Clean(ExamQuestionKind kind, string? text)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        var max = kind == ExamQuestionKind.Written ? MaxWrittenLength : MaxLength;
        return text.Length > max ? text[..max] : text;
    }

    /// <summary>12,5 · 12.5 · -3 · 1/2 · x = 4 · 5 q (vahid nəzərə alınmır).</summary>
    private static (decimal Top, decimal Bottom)? Number(string? text)
    {
        var clean = Regex.Replace(text ?? string.Empty, @"\s+", string.Empty).Replace('−', '-').Replace('–', '-').Replace(',', '.');
        var match = NumberPattern().Match(clean);
        if (!match.Success) return null;

        // 28 rəqəmdən uzun ədəd vurmada daşardı — belə cavab onsuz da yoxdur.
        if (!Read(match.Groups[1].Value, out var top)) return null;
        var bottom = 1m;
        if (match.Groups[2].Success && (!Read(match.Groups[2].Value, out bottom) || bottom == 0)) return null;
        return (top, bottom);

        static bool Read(string value, out decimal number)
        {
            number = 0;
            return value.Length <= 13
                   && decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number);
        }
    }

    /// <summary>"1,2,4", "1 2 4" və "124" eynidir. Ayırıcısız yazıda hər simvol bir bənddir.</summary>
    private static List<string> Choice(string? text)
    {
        var tokens = Tokens().Matches(Fold(text)).Select(m => m.Value).Where(t => t != "və").ToList();
        if (tokens.Count == 1) tokens = tokens[0].Select(c => c.ToString()).ToList();
        return tokens.Distinct().ToList();
    }

    /// <summary>"1-a,c; 2-b" → 1: {a, c}, 2: {b}. Sol tərəf hərf, sağ tərəf rəqəm də ola bilər (a-1,3).</summary>
    private static SortedDictionary<string, HashSet<char>> Match(string? text)
    {
        var clean = Fold(text);
        var result = new SortedDictionary<string, HashSet<char>>(Comparer<string>.Create(
            (a, b) => a.Length != b.Length ? a.Length - b.Length : string.CompareOrdinal(a, b)));
        var first = clean.FirstOrDefault(char.IsLetterOrDigit);
        if (first == default) return result;

        var byDigit = char.IsDigit(first);
        foreach (Match pair in (byDigit ? DigitPairs() : LetterPairs()).Matches(clean))
        {
            var values = pair.Groups[2].Value.Where(c => byDigit ? char.IsLetter(c) : char.IsDigit(c));
            if (!result.TryGetValue(pair.Groups[1].Value, out var set)) result[pair.Groups[1].Value] = set = new HashSet<char>();
            set.UnionWith(values);
        }
        return result;
    }

    /// <summary>Kiçik hərf; azərbaycanca ı/İ və klaviaturası rusca qalmış şagirdin а, с, е hərfləri.</summary>
    private static string Fold(string? text) =>
        (text ?? string.Empty).Replace('İ', 'i').Replace('ı', 'i').ToLowerInvariant()
            .Replace('а', 'a').Replace('с', 'c').Replace('е', 'e');

    [GeneratedRegex(@"^(?:[^\d=+-]*=)?([+-]?\d+(?:\.\d+)?)(?:/(\d+(?:\.\d+)?))?[^\d]*$")]
    private static partial Regex NumberPattern();

    [GeneratedRegex(@"[\p{L}\d]+")]
    private static partial Regex Tokens();

    [GeneratedRegex(@"(\d+)(\D*)")]
    private static partial Regex DigitPairs();

    [GeneratedRegex(@"(\p{L})(\P{L}*)")]
    private static partial Regex LetterPairs();
}
