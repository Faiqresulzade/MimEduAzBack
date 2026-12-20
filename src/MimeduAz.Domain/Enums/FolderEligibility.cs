namespace MimeduAz.Domain.Enums;

/// <summary>İstifadəçi qovluğa qoşula bilərmi: diplomu və video zəngi yoxlanılmış həmin fənn müəllimi olmalıdır.</summary>
public enum FolderEligibility
{
    Ok = 0,
    NotSubmitted = 1,
    Pending = 2,
    Rejected = 3,
    WrongSubject = 4,
    VideoCallNeeded = 5
}
