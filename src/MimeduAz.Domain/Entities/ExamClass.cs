using MimeduAz.Domain.Enums;

namespace MimeduAz.Domain.Entities;

/// <summary>
/// Sınağın bir sinfə verilməsi. Şagird hesab açmır: kodu və ya linki açıb yalnız adını yazır.
/// </summary>
public class ExamClass
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ExamId { get; set; }
    public Exam? Exam { get; set; }

    /// <summary>
    /// Sinfi yaradan müəllim — başqasının pulsuz sınağını da öz sinfinə verə bilir. Nəticəni yalnız o görür.
    /// null — bu sütundan əvvəl yaradılıb, sınağın müəllifinindir.
    /// </summary>
    public Guid? OwnerId { get; set; }
    public ApplicationUser? Owner { get; set; }

    /// <summary>Müəllimin verdiyi ad, məs. "7b".</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Şagirdin yazdığı qısa kod (oxşar hərf və rəqəmlər işlədilmir).</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>Bağlı olanda yeni şagird başlaya bilmir; başlayan bitirə bilir.</summary>
    public bool IsOpen { get; set; } = true;

    /// <summary>Təhvil verəndən sonra şagird düzgün cavabları görsün.</summary>
    public bool ShowAnswers { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<ExamClassAttempt> Attempts { get; set; } = new List<ExamClassAttempt>();
}

/// <summary>
/// Hesabsız şagirdin cəhdi. Ad və cavablardan (mətn, yazılı cavabın şəkli) başqa heç nə saxlanılmır (uşaq məlumatı — minimum).
/// </summary>
public class ExamClassAttempt
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ClassId { get; set; }
    public ExamClass? Class { get; set; }

    public string StudentName { get; set; } = string.Empty;

    /// <summary>Təkrar başlamanın qarşısını almaq üçün normallaşdırılmış ad.</summary>
    public string NameKey { get; set; } = string.Empty;

    /// <summary>Şagirdin brauzerində qalan gizli açar — cəhdi yalnız bununla davam etdirmək olur.</summary>
    public Guid Token { get; set; } = Guid.NewGuid();

    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public ExamAttemptStatus Status { get; set; } = ExamAttemptStatus.InProgress;

    /// <summary>
    /// Seçilmiş variantlar, sualların sırası ilə; -1 — cavabsız. Cəhd olanda suallar dəyişmir,
    /// ona görə sıra sabitdir. Sınaq gedərkən də yazılır ki, internet kəsilsə cavab itməsin.
    /// </summary>
    public int[] Answers { get; set; } = Array.Empty<int>();

    /// <summary>Açıq sualların cavabları, sualların sırası ilə; boş — cavabsız. Açıq sual yoxdursa null.</summary>
    public string[]? TextAnswers { get; set; }

    /// <summary>Yazılı cavabların balı, sualların sırası ilə; -1 — yoxlanmayıb. Heç biri yoxlanmayıbsa null.</summary>
    public decimal[]? GivenPoints { get; set; }

    public int CorrectCount { get; set; }
    public int QuestionCount { get; set; }
    public int ScorePercent { get; set; }

    /// <summary>Müəllimin hələ yoxlamadığı yazılı cavabların sayı. 0-dan böyükdürsə bal yekun deyil.</summary>
    public int PendingCount { get; set; }

    /// <summary>Yazılı cavabların şəkilləri.</summary>
    public ICollection<ExamAnswerPhoto> Photos { get; set; } = new List<ExamAnswerPhoto>();
}
