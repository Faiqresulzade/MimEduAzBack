using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

/// <summary>
/// Cəhdin balı. Hər sualın çəkisi onun balıdır (müəllim təyin etməyibsə 1).
/// Bal təyin edilməyən sınaqda faiz əvvəlki kimi «düz cavab / sual sayı»dır.
/// </summary>
public sealed record ExamScore(int Percent, int CorrectCount, int PendingCount, decimal Points, int MaxPoints)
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

    public static ExamScore Of(IEnumerable<(ExamQuestion Question, decimal? Earned)> items)
    {
        var correct = 0;
        var pending = 0;
        var points = 0m;
        var max = 0;

        foreach (var (question, earned) in items)
        {
            var full = question.Points;
            max += full;
            if (earned is null) pending++;
            else points += earned.Value;
            if (earned == full) correct++;
        }

        return new ExamScore(
            max == 0 ? 0 : (int)Math.Round(points * 100 / max, MidpointRounding.AwayFromZero),
            correct, pending, points, max);
    }
}
