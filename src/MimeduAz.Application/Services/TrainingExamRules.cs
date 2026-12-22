using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

/// <summary>Təlimin yekun imtahanının qaydaları: nə vaxt açılır, nə vaxt təkrar verilir.</summary>
public static class TrainingExamRules
{
    public static readonly TimeSpan RetryAfter = TimeSpan.FromHours(24);

    private static readonly TimeSpan BakuOffset = TimeSpan.FromHours(4);

    /// <summary>İmtahan hələ bağlıdırsa səbəb, açıqdırsa null.</summary>
    public static string? LockedReason(Training training, int completedLessons, int totalLessons)
    {
        var lastDay = training.EndDate ?? training.StartDate;
        if (lastDay is { } day && DateOnly.FromDateTime(DateTime.UtcNow + BakuOffset) < day)
        {
            return $"İmtahan təlimin son günü, {day:dd.MM.yyyy} tarixində açılacaq.";
        }

        return completedLessons < totalLessons
            ? "İmtahan bütün dərslərə baxıb «Tamamladım» basandan sonra açılır."
            : null;
    }

    /// <summary>Keçməyənin yenidən verə biləcəyi an. Keçibsə və ya cəhd davam edirsə null.</summary>
    public static DateTime? RetryAt(ExamAttempt attempt)
    {
        if (attempt.Passed) return null;
        // Yarımçıq qoyulub vaxtı bitən cəhd bazada hələ InProgress ola bilər (30 saniyə göndərmə güzəşti ilə).
        var ended = attempt.Status != ExamAttemptStatus.InProgress
                    || DateTime.UtcNow > attempt.ExpiresAt.AddSeconds(30);
        return ended ? (attempt.SubmittedAt ?? attempt.ExpiresAt) + RetryAfter : null;
    }

    public static bool CanRetake(ExamAttempt attempt, DateTime now) => RetryAt(attempt) is { } at && now >= at;

    public static string RetryLabel(ExamAttempt attempt) =>
        $"{(RetryAt(attempt) ?? DateTime.UtcNow) + BakuOffset:dd.MM.yyyy, HH:mm}";
}
