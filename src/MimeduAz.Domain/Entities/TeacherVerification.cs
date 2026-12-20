using MimeduAz.Domain.Enums;

namespace MimeduAz.Domain.Entities;

/// <summary>
/// Müəllimin ixtisasının təsdiqi (bank tələbi). Hər istifadəçinin bir qeydi olur — rədd ediləndən
/// sonra yenidən göndərilsə həmin qeyd yenilənir. Sənədin faylı qərardan sonra silinir.
/// </summary>
public class TeacherVerification
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }
    public ApplicationUser? User { get; set; }

    /// <summary>Ad və soyad — sənəddəki ilə tutuşdurulur.</summary>
    public string FullName { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;

    /// <summary>Adminin əlavə etdiyi digər təsdiqlənmiş fənlər (ikili ixtisas), hər sətirdə biri.</summary>
    public string? ExtraSubjects { get; set; }

    /// <summary>Video zəngdə yoxlanılıb. null — hələ yox; müəllim qovluğu onsuz açılmır.</summary>
    public DateTime? VideoCheckedAt { get; set; }

    /// <summary>İşlədiyi məktəb. null — hələ işləmir.</summary>
    public string? School { get; set; }

    /// <summary>Müəllimin qeydi, məs. diplomda əvvəlki soyadı.</summary>
    public string? Note { get; set; }

    public TeacherDocumentType DocumentType { get; set; }

    /// <summary>Sənədin saxlama yolu. Qərardan sonra fayl silinir və null olur.</summary>
    public string? FilePath { get; set; }

    public TeacherVerificationStatus Status { get; set; } = TeacherVerificationStatus.Pending;
    public string? RejectionReason { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? DecidedAt { get; set; }
}
