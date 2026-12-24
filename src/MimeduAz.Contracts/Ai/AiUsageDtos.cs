namespace MimeduAz.Contracts.Ai;

/// <summary>
/// Bir AI funksiyası üzrə müəllimin limiti. Feature: card, openGrade, solve, keyExtract, criteria, standards, syllabus, examImport, classResults.
/// Period: month (hər ayın 1-də sıfırlanır), total (bir dəfəlik), none (limitsiz).
/// </summary>
public sealed record AiFeatureQuotaDto(
    string Feature,
    string Label,
    string Period,
    int Limit,
    int Used,
    int Remaining,
    DateTime? ResetsAt);

public sealed record AiQuotaDto(
    IReadOnlyList<AiFeatureQuotaDto> Features,
    /// <summary>Bu gün saytın ümumi AI limiti dolub — AI hamı üçün dayanıb.</summary>
    bool GlobalPaused,
    /// <summary>Admin — müəllim limitlərinə tabe deyil.</summary>
    bool Unlimited,
    /// <summary>Aylıq xərc həddi dolub — AI növbəti ayın 1-nə qədər dayanıb (GlobalPaused da true olur).</summary>
    bool BudgetPaused = false);

public sealed record AiPeriodTotalsDto(
    string Period,
    int Requests,
    int Failed,
    int PromptTokens,
    int CompletionTokens,
    decimal CostUsd);

public sealed record AiFeatureTotalsDto(string Feature, string Label, int Requests, decimal CostUsd);

public sealed record AiTeacherUsageDto(
    Guid UserId,
    string FullName,
    string Email,
    int RequestsThisMonth,
    decimal CostThisMonthUsd,
    decimal CostTotalUsd,
    DateTime? LastUsedAt,
    IReadOnlyList<AiFeatureQuotaDto> Quotas);

public sealed record AiUsageLogDto(
    DateTime CreatedAt,
    string? FullName,
    string? Email,
    string Feature,
    string Label,
    bool Success,
    string Model,
    int PromptTokens,
    int CompletionTokens,
    decimal CostUsd,
    bool CostEstimated,
    int Images);

public sealed record AiLimitSettingsDto(
    int CardsPerMonth,
    int OpenGradeTotal,
    int SolveTotal,
    int KeyExtractPerMonth,
    int CriteriaPerMonth,
    int StandardsPerMonth,
    int GlobalDailyRequests,
    int MaxImagesPerRequest,
    decimal MonthlyBudgetUsd,
    int ExamImportPerMonth);

public sealed record AiUsageSummaryDto(
    string Model,
    AiLimitSettingsDto Limits,
    int TodayRequests,
    bool GlobalPausedToday,
    DateTime? GlobalPausedAt,
    IReadOnlyList<AiPeriodTotalsDto> Totals,
    IReadOnlyList<AiFeatureTotalsDto> FeaturesThisMonth,
    IReadOnlyList<AiTeacherUsageDto> Teachers,
    IReadOnlyList<AiUsageLogDto> Recent,
    /// <summary>Aylıq xərc həddi dolub.</summary>
    bool BudgetPausedThisMonth);

/// <summary>Adminin paneldən saxladığı ümumi limitlər (hamısı birlikdə göndərilir).</summary>
public sealed record UpdateAiLimitsRequest(
    int CardsPerMonth,
    int OpenGradeTotal,
    int SolveTotal,
    int KeyExtractPerMonth,
    int CriteriaPerMonth,
    int StandardsPerMonth,
    int GlobalDailyRequests,
    decimal MonthlyBudgetUsd,
    /// <summary>null — köhnə tətbiq göndərməyib, dəyər olduğu kimi qalır.</summary>
    int? ExamImportPerMonth = null);

/// <summary>Müəllimə əlavə limit: aylıq funksiyada yalnız bu ay üçün, ümumi limitlidə daimi.</summary>
public sealed class GrantAiQuotaRequest
{
    public string Email { get; set; } = string.Empty;
    public string Feature { get; set; } = string.Empty;
    public int Amount { get; set; }
    public string? Note { get; set; }
}
