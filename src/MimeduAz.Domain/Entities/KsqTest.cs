namespace MimeduAz.Domain.Entities;

/// <summary>
/// KSQ (kiçik summativ qiymətləndirmə) cavab kartı yoxlaması üçün müəllimin açarı.
/// Bir test bir neçə sinifdə istifadə oluna bilər; A və B variantının açarı ayrıdır.
/// </summary>
public class KsqTest
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }
    public ApplicationUser? User { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Hər qapalı sualın balı (sıra ilə). Uzunluq = qapalı sual sayı.</summary>
    public List<int> ClosedPoints { get; set; } = new();

    /// <summary>Hər açıq sualın maksimum balı. Uzunluq = açıq sual sayı.</summary>
    public List<int> OpenPoints { get; set; } = new();

    /// <summary>A variantının düzgün cavabları ("A".."E", seçilməyibsə null).</summary>
    public List<string?> KeyA { get; set; } = new();

    /// <summary>B variantının düzgün cavabları.</summary>
    public List<string?> KeyB { get; set; } = new();

    /// <summary>Hər qapalı sualın kurikulum standartı ("1.1.2"; bir neçə kod vergüllə). Boşdursa "".</summary>
    public List<string> ClosedStandards { get; set; } = new();

    /// <summary>Hər açıq sualın standartı.</summary>
    public List<string> OpenStandards { get; set; } = new();

    /// <summary>Açıq suallar: mətn, meyar (hər bənd və balı), müəllimin həlli — AI ballama üçün.</summary>
    public List<KsqOpenQuestion> OpenQuestions { get; set; } = new();

    /// <summary>Təhlil sənədi üçün: fənn (məs. "Kimya").</summary>
    public string Fenn { get; set; } = string.Empty;

    /// <summary>Təhlil sənədi üçün: KSQ nömrəsi (məs. "2").</summary>
    public string KsqNo { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<KsqResult> Results { get; set; } = new List<KsqResult>();
}

/// <summary>Açıq sualın meyarı. jsonb sütununda saxlanır.</summary>
public sealed record KsqOpenQuestion
{
    /// <summary>Sualın mətni (istəyə görə).</summary>
    public string Sual { get; set; } = string.Empty;

    /// <summary>Qiymətləndirmə meyarı: hər bənd və onun balı, hər sətirdə biri.</summary>
    public string Meyar { get; set; } = string.Empty;

    /// <summary>Düzgün cavab / nümunə həll — yalnız müəllim üçün. Boşdursa AI sualı özü həll edir.</summary>
    public string Cavab { get; set; } = string.Empty;
}
