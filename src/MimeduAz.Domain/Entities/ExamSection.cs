namespace MimeduAz.Domain.Entities;

/// <summary>
/// Sınağın fənn bölməsi, məs. "Riyaziyyat — 30 sual".
/// Nəticə həm ümumi, həm də bölmə üzrə ayrıca hesablanır.
/// </summary>
public class ExamSection
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ExamId { get; set; }
    public Exam? Exam { get; set; }

    public int OrderIndex { get; set; }

    /// <summary>Bölmənin fənni, məs. "Riyaziyyat".</summary>
    public string Subject { get; set; } = string.Empty;

    /// <summary>
    /// DİM qəbul sınağında fənnin ən yüksək balı: 100 (əmsal 1) və ya 150 (əmsal 1,5). null — adi sınaq.
    /// </summary>
    public int? DimMax { get; set; }

    /// <summary>DİM buraxılış fənni: bal həmişə 100-lükdür, səhv düzü aparmır. false — qəbul (blok) və ya adi sınaq.</summary>
    public bool IsGraduation { get; set; }

    public ICollection<ExamQuestion> Questions { get; set; } = new List<ExamQuestion>();
}
