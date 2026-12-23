using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

/// <summary>
/// Cəhdin balı. Hər sualın çəkisi onun balıdır (müəllim təyin etməyibsə 1).
/// DİM bölməsində (<see cref="ExamSection.DimMax"/>) bal <see cref="DimScoring"/> ilə hesablanır.
/// Bal təyin edilməyən sınaqda faiz əvvəlki kimi «düz cavab / sual sayı»dır.
/// </summary>
public sealed record ExamScore(int Percent, int CorrectCount, int PendingCount, decimal Points, int MaxPoints, int WrongCount)
{
    public const int MaxQuestionPoints = 100;

    /// <summary>Sualdan qazanılan bal. null — müəllim hələ yoxlamayıb. Boş qoyulan yazılı cavab 0-dır.</summary>
    public static decimal? Earned(ExamQuestion question, int? selectedIndex, string? text, decimal? given, bool hasPhotos)
    {
        if (question.Kind == ExamQuestionKind.Written)
        {
            return !hasPhotos && OpenAnswer.Clean(question.Kind, text) is null ? 0 : given;
        }

        return OpenAnswer.IsCorrect(question, selectedIndex, text) ? question.Points : 0;
    }

    /// <summary>
    /// Bölmə üzrə bal. <paramref name="outcome"/> — qazanılan bal (null — yoxlanmayıb) və qapalı sualda səhv seçimdirmi.
    /// </summary>
    public static ExamScore Of(ExamSection section, Func<ExamQuestion, (decimal? Earned, bool Wrong)> outcome)
    {
        var items = section.Questions.Select(q => (Question: q, Result: outcome(q))).ToList();
        var correct = items.Count(x => x.Result.Earned == x.Question.Points);
        var pending = items.Count(x => x.Result.Earned is null);
        var wrong = items.Count(x => x.Result.Wrong);

        if (section.DimMax is { } dimMax)
        {
            var relative = DimScoring.Relative(
                items.Select(x => (x.Question.Kind, x.Result.Earned ?? 0, x.Result.Wrong)).ToList(), section.IsGraduation);
            return new ExamScore(
                Round(relative), correct, pending,
                Math.Round(relative * dimMax / 100, 1, MidpointRounding.AwayFromZero), dimMax, wrong);
        }

        var points = items.Sum(x => x.Result.Earned ?? 0);
        var max = items.Sum(x => x.Question.Points);
        return new ExamScore(max == 0 ? 0 : Round(points * 100 / max), correct, pending, points, max, wrong);
    }

    /// <summary>Bütün sınaq: bölmələrin balları toplanır.</summary>
    public static ExamScore Of(Exam exam, Func<ExamQuestion, (decimal? Earned, bool Wrong)> outcome)
    {
        var parts = exam.Sections.Select(s => Of(s, outcome)).ToList();
        var points = parts.Sum(p => p.Points);
        var max = parts.Sum(p => p.MaxPoints);
        return new ExamScore(
            max == 0 ? 0 : Round(points * 100 / max),
            parts.Sum(p => p.CorrectCount), parts.Sum(p => p.PendingCount), points, max, parts.Sum(p => p.WrongCount));
    }

    private static int Round(decimal value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}

/// <summary>
/// DİM qəbul imtahanının (II mərhələ) bal qaydası, fənn üzrə 22 qapalı + 5 kodlaşdırılan + 3 yazılı:
/// NBq = (Dq − Yq/4)·100/33, mənfi olsa 0; NBa = (Dkod + 2·Dyazılı)·100/33; hər biri 0,1-ə qədər yuvarlaqlaşır.
/// Fənnin balı = (NBq + NBa) × əmsal (1 və ya 1,5).
/// Buraxılışda (I mərhələ) səhv düzü aparmır: NB = (qapalı + kod + 2·yazılı)·100/xam bal. Mənbə: dim.gov.az, «Balların hesablanma qaydası».
/// </summary>
public static class DimScoring
{
    /// <summary>Yazılı tapşırıq 0, 1/3, 1/2, 2/3, 1 ilə qiymətləndirilir və ikiyə vurulur — sualın balı 2-dir.</summary>
    public const int WrittenPoints = 2;

    /// <summary>Kimyada və başqa fənlərdə fənnin ən yüksək balı.</summary>
    public static bool IsValidMax(int max) => max is 100 or 150;

    public static int PointsOf(ExamQuestionKind kind) => kind == ExamQuestionKind.Written ? WrittenPoints : 1;

    /// <summary>
    /// Nisbi bal, 0–100. Sualların sayı 30-luq formatdan fərqlidirsə, 33-ün yerinə onların xam balı götürülür —
    /// tam cavab yenə 100 olur.
    /// </summary>
    public static decimal Relative(IReadOnlyCollection<(ExamQuestionKind Kind, decimal Earned, bool Wrong)> items, bool graduation)
    {
        var max = items.Sum(x => PointsOf(x.Kind));
        if (max == 0) return 0;

        var closed = items.Where(x => x.Kind == ExamQuestionKind.Closed).Sum(x => x.Earned);
        if (!graduation) closed -= items.Count(x => x.Wrong) / 4m;
        var open = items.Where(x => x.Kind != ExamQuestionKind.Closed)
            .Sum(x => x.Kind == ExamQuestionKind.Written ? Exact(x.Earned) : x.Earned);
        if (graduation) return Scale(closed + open);
        return Math.Min(100, Scale(Math.Max(0, closed)) + Scale(open));

        decimal Scale(decimal raw) => Math.Round(raw * 100 / max, 1, MidpointRounding.AwayFromZero);
    }

    /// <summary>Bazada 0,67 kimi saxlanan 1/3-lər dəqiq kəsrə qaytarılır ki, üç dəfə 1/3 düz 1 olsun.</summary>
    private static decimal Exact(decimal earned)
    {
        var thirds = Math.Round(earned * 3);
        return Math.Abs(earned - thirds / 3) < 0.01m ? thirds / 3 : earned;
    }
}
