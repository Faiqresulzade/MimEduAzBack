using MimeduAz.Domain.Enums;

namespace MimeduAz.Contracts.Verification;

/// <summary>Müəllimin öz təsdiq müraciəti. Sənədin özü qaytarılmır.</summary>
public sealed record TeacherVerificationDto(
    Guid Id,
    string FullName,
    string Subject,
    string? School,
    string? Note,
    TeacherDocumentType DocumentType,
    TeacherVerificationStatus Status,
    string? RejectionReason,
    DateTime CreatedAt,
    DateTime? DecidedAt,
    /// <summary>Müraciətdəki fənn və adminin əlavə etdikləri. Müəllim qovluqları buna görə açılır.</summary>
    IReadOnlyList<string> Subjects,
    DateTime? VideoCheckedAt);

/// <summary>Admin üçün: hesabdakı ad və e-poçt sənədlə tutuşdurmaq üçündür.</summary>
public sealed record AdminTeacherVerificationDto(
    Guid Id,
    Guid UserId,
    string AccountName,
    string AccountEmail,
    string? Phone,
    string FullName,
    string Subject,
    string? School,
    string? Note,
    TeacherDocumentType DocumentType,
    TeacherVerificationStatus Status,
    string? RejectionReason,
    /// <summary>Sənəd hələ saxlanılır (yalnız qərara qədər).</summary>
    bool HasDocument,
    DateTime CreatedAt,
    DateTime? DecidedAt,
    /// <summary>Müraciətdəki fənn və adminin əlavə etdikləri. Müəllim qovluqları buna görə açılır.</summary>
    IReadOnlyList<string> Subjects,
    DateTime? VideoCheckedAt);

/// <summary>multipart/form-data ilə, sənəd "file" sahəsində göndərilir.</summary>
public sealed class SubmitTeacherVerificationRequest
{
    public string FullName { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;

    /// <summary>Boşdursa — hələ işləmir.</summary>
    public string? School { get; set; }
    public string? Note { get; set; }
    public TeacherDocumentType DocumentType { get; set; }
}

/// <summary>İkili ixtisas üçün əlavə fənlər (müraciətdəki fənn həmişə qalır).</summary>
public sealed class UpdateVerificationSubjectsRequest
{
    public List<string> ExtraSubjects { get; set; } = new();
}

public sealed class VideoCheckRequest
{
    public bool Done { get; set; }
}

public sealed class RejectTeacherVerificationRequest
{
    public string? Reason { get; set; }
}
