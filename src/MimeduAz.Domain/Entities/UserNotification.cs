namespace MimeduAz.Domain.Entities;

/// <summary>Saytın içindəki bildiriş (zəng nişanı). İstifadəçi silinəndə birlikdə silinir.</summary>
public class UserNotification
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }
    public ApplicationUser? User { get; set; }

    /// <summary><see cref="Constants.NotificationKinds"/> dəyərlərindən biri.</summary>
    public string Kind { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;

    /// <summary>Saytdaxili ünvan, məs. "/panel/tesdiq". null — keçid yoxdur.</summary>
    public string? Link { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReadAt { get; set; }
}
