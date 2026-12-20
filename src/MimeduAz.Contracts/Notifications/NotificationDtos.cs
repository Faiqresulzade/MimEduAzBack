using MimeduAz.Domain.Enums;

namespace MimeduAz.Contracts.Notifications;

public sealed record NotificationDto(
    Guid Id,
    string Kind,
    string Title,
    string Body,
    string? Link,
    DateTime CreatedAt,
    bool IsRead);

public sealed record UnreadCountDto(int Count);

public sealed class SendMessageRequest
{
    public string Text { get; set; } = string.Empty;
}

/// <summary>Müəllimin satış təsdiqi ilə bağlı vəziyyəti (moderasiya ekranı üçün).</summary>
public sealed record SellerStatusDto(
    Guid UserId,
    /// <summary>Sənəd sorğusunun göndərildiyi son vaxt.</summary>
    DateTime? RequestedAt,
    /// <summary>Müəllim sorğunu saytda nə vaxt gördü. null — hələ görməyib.</summary>
    DateTime? SeenAt,
    /// <summary>Müəllim sənəd göndəribsə onun vəziyyəti.</summary>
    TeacherVerificationStatus? Verification);
