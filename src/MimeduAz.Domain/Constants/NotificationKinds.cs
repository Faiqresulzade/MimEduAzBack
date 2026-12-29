namespace MimeduAz.Domain.Constants;

public static class NotificationKinds
{
    public const string Approved = "approved";
    public const string Rejected = "rejected";
    public const string Removed = "removed";
    public const string Verification = "verification";
    /// <summary>Admin ödənişli satış üçün müəllimdən ixtisas sənədi istəyib.</summary>
    public const string VerificationRequest = "verification-request";
    public const string Payout = "payout";
    public const string Exam = "exam";
    public const string Folder = "folder";
    /// <summary>Kitab sifarişi və göndərilməsi.</summary>
    public const string Book = "book";
    /// <summary>Adminin yazdığı mesaj.</summary>
    public const string Message = "message";
    /// <summary>Admin üçün: baxılmalı yeni iş var.</summary>
    public const string Admin = "admin";
}
