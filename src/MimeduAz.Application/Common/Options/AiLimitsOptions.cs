namespace MimeduAz.Application.Common.Options;

/// <summary>
/// AI limitləri — hamısı bir yerdə. appsettings.json-da "AiLimits" bölməsi və ya Render-də
/// mühit dəyişəni ilə dəyişdirilir, məs. <c>AiLimits__CardsPerMonth=300</c>.
/// Aylıq sayğaclar hər ayın 1-də (Bakı vaxtı) sıfırlanır. Admin rolu müəllim limitlərinə tabe deyil,
/// amma gündəlik ümumi limitə tabedir.
/// </summary>
public sealed class AiLimitsOptions
{
    public const string SectionName = "AiLimits";

    /// <summary>Cavab kartının şəkildən oxunması — müəllim başına ayda.</summary>
    public int CardsPerMonth { get; set; } = 250;

    /// <summary>Açıq sualın AI ilə yoxlanması — müəllim başına ÜMUMİLİKDƏ (bir dəfəlik sınaq).</summary>
    public int OpenGradeTotal { get; set; } = 5;

    /// <summary>Sual vərəqindən açar çıxarmaq (AI həll edir) — müəllim başına ÜMUMİLİKDƏ.</summary>
    public int SolveTotal { get; set; } = 2;

    /// <summary>Açarı Word faylından / şəkildən oxumaq — ayda.</summary>
    public int KeyExtractPerMonth { get; set; } = 20;

    /// <summary>Meyarı şəkildən oxumaq — ayda.</summary>
    public int CriteriaPerMonth { get; set; } = 20;

    /// <summary>Standartları KSQ vərəqindən oxumaq — ayda.</summary>
    public int StandardsPerMonth { get; set; } = 20;

    /// <summary>Hazır testdən sınaq suallarını oxumaq — ayda.</summary>
    public int ExamImportPerMonth { get; set; } = 5;

    /// <summary>Sinfin hazır nəticə siyahısını şəkildən oxumaq — ayda. Yalnız konfiqurasiyadan dəyişir.</summary>
    public int ClassResultsPerMonth { get; set; } = 20;

    /// <summary>Bir sınaq oxunuşuna ən çox neçə səhifə (şəkil).</summary>
    public int MaxExamImportImages { get; set; } = 8;

    /// <summary>Bütün sayt üzrə gündə ən çox AI sorğusu (uğursuzlar da sayılır). Dolanda o gün AI hamı üçün dayanır.</summary>
    public int GlobalDailyRequests { get; set; } = 300;

    /// <summary>
    /// Bütün sayt üzrə aylıq AI xərci həddi (USD). 80%-də adminə bildiriş gedir, dolanda AI ayın sonuna
    /// qədər hamı üçün dayanır.
    /// </summary>
    public decimal MonthlyBudgetUsd { get; set; } = 10m;

    /// <summary>Bir AI sorğusuna ən çox neçə şəkil göndərilə bilər.</summary>
    public int MaxImagesPerRequest { get; set; } = 3;

    /// <summary>Gün və ay sərhədləri üçün saat qurşağı (Bakı = +4).</summary>
    public int TimeZoneOffsetHours { get; set; } = 4;

    /// <summary>OpenRouter xərci qaytarmayanda təxmini hesab üçün qiymət (USD / 1 milyon token).</summary>
    public decimal InputPricePerMillionTokens { get; set; } = 1m;
    public decimal OutputPricePerMillionTokens { get; set; } = 5m;

    /// <summary>Paneldən dəyişdirilmiş dəyərlərlə birləşmiş nüsxə (orijinal obyekt dəyişmir).</summary>
    public AiLimitsOptions With(Domain.Entities.AiSettings? s)
    {
        var copy = (AiLimitsOptions)MemberwiseClone();
        if (s is null)
        {
            return copy;
        }

        copy.CardsPerMonth = s.CardsPerMonth ?? CardsPerMonth;
        copy.OpenGradeTotal = s.OpenGradeTotal ?? OpenGradeTotal;
        copy.SolveTotal = s.SolveTotal ?? SolveTotal;
        copy.KeyExtractPerMonth = s.KeyExtractPerMonth ?? KeyExtractPerMonth;
        copy.CriteriaPerMonth = s.CriteriaPerMonth ?? CriteriaPerMonth;
        copy.StandardsPerMonth = s.StandardsPerMonth ?? StandardsPerMonth;
        copy.ExamImportPerMonth = s.ExamImportPerMonth ?? ExamImportPerMonth;
        copy.GlobalDailyRequests = s.GlobalDailyRequests ?? GlobalDailyRequests;
        copy.MonthlyBudgetUsd = s.MonthlyBudgetUsd ?? MonthlyBudgetUsd;
        return copy;
    }
}
