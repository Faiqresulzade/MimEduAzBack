using MimeduAz.Domain.Enums;

namespace MimeduAz.Contracts.Folders;

public sealed record FolderDto(
    Guid Id,
    string Name,
    string Subject,
    string Description,
    IReadOnlyList<string> Contents,
    decimal Price,
    int DurationDays,
    /// <summary>Cari istifadəçinin girişinin bitmə vaxtı; heç almayıbsa null.</summary>
    DateTime? MyAccessUntil,
    bool HasAccess,
    string? PosterUrl,
    string? GuideVideoUrl,
    /// <summary>Aşağıdakılar yalnız girişi aktiv olana göndərilir.</summary>
    string? DriveUrl,
    string? ContactPhone,
    /// <summary>null — müəllim Gmail-ini hələ yazmayıb.</summary>
    string? DriveEmail,
    /// <summary>Qoşula bilərmi (diplom, video zəng və fənn). null — daxil olmayıb.</summary>
    FolderEligibility? Eligibility,
    string? RejectionReason,
    /// <summary>Təsdiqlənmiş fənləri.</summary>
    IReadOnlyList<string> MySubjects);

public sealed record AdminFolderDto(
    Guid Id,
    string Name,
    string Subject,
    string Description,
    IReadOnlyList<string> Contents,
    decimal Price,
    int DurationDays,
    string? DriveUrl,
    string? ContactPhone,
    string? GuideVideoUrl,
    string? PosterUrl,
    bool IsPublished,
    int ActiveMembers,
    int InCarts);

/// <summary>Poster yükləmə modeli (ASP.NET tiplərindən asılı deyil).</summary>
public sealed record FolderPosterUpload(Stream Content, string FileName, long Length);

public sealed class SaveFolderRequest
{
    public string Name { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<string> Contents { get; set; } = new();
    public decimal Price { get; set; }
    public int DurationDays { get; set; } = 30;
    public string? DriveUrl { get; set; }
    public string? ContactPhone { get; set; }
    public string? GuideVideoUrl { get; set; }
    public bool IsPublished { get; set; }
}

public sealed record FolderMemberDto(
    Guid MembershipId,
    Guid UserId,
    string FullName,
    string? Email,
    string? DriveEmail,
    string? Phone,
    DateTime ExpiresAt,
    bool IsActive,
    /// <summary>Ok deyilsə, müddəti bitməsə də giriş bağlıdır.</summary>
    FolderEligibility Eligibility);

public sealed record FolderCartInterestDto(
    Guid UserId, string FullName, string? Email, string? Phone, DateTime AddedAt,
    FolderEligibility Eligibility);

public sealed record FolderMembersDto(
    IReadOnlyList<FolderMemberDto> Members,
    IReadOnlyList<FolderCartInterestDto> InCarts);

/// <summary>Adminin əl ilə verdiyi giriş (məs. Google Forms-dan gələn müəllim).</summary>
public sealed class GrantFolderRequest
{
    public string Email { get; set; } = string.Empty;
    public int Days { get; set; } = 30;
}

public sealed class UpdateDriveEmailRequest
{
    public string Email { get; set; } = string.Empty;
}
