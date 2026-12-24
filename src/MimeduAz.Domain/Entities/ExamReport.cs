namespace MimeduAz.Domain.Entities;

/// <summary>«Şikayət et»: istifadəçi kataloqdakı sınağın başqasından köçürüldüyünü və ya səhv olduğunu bildirir.</summary>
public class ExamReport
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ExamId { get; set; }
    public Exam? Exam { get; set; }

    /// <summary>Şikayəti yazan. Sınağın müəllifinə göstərilmir.</summary>
    public Guid UserId { get; set; }
    public ApplicationUser? User { get; set; }

    public string Text { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>null — admin hələ baxmayıb.</summary>
    public DateTime? ResolvedAt { get; set; }
}
