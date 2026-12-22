namespace MimeduAz.Domain.Entities;

/// <summary>
/// Adminin paneldən dəyişdiyi AI limitləri — tək sətir (<see cref="SingletonId"/>).
/// null sahə: konfiqurasiyadakı (appsettings / Render) dəyər işləyir.
/// </summary>
public class AiSettings
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;
    public int? CardsPerMonth { get; set; }
    public int? OpenGradeTotal { get; set; }
    public int? SolveTotal { get; set; }
    public int? KeyExtractPerMonth { get; set; }
    public int? CriteriaPerMonth { get; set; }
    public int? StandardsPerMonth { get; set; }
    public int? ExamImportPerMonth { get; set; }
    public int? GlobalDailyRequests { get; set; }

    /// <summary>Bütün sayt üzrə aylıq AI xərci həddi (USD).</summary>
    public decimal? MonthlyBudgetUsd { get; set; }

    /// <summary>80% və 100% bildirişinin göndərildiyi ayın başlanğıcı — ayda bir dəfə göndərilsin.</summary>
    public DateTime? BudgetWarnedMonth { get; set; }
    public DateTime? BudgetStoppedMonth { get; set; }

    public DateTime? UpdatedAt { get; set; }
}
