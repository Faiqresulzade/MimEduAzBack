namespace MimeduAz.Domain.Enums;

public enum TeacherVerificationStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}

/// <summary>Müəllimin ixtisasını təsdiq edən sənədin növü.</summary>
public enum TeacherDocumentType
{
    Diploma = 0,
    Certificate = 1,
    /// <summary>İş yerindən arayış.</summary>
    Employment = 2
}
