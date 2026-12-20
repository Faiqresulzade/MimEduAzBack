namespace MimeduAz.Domain.Entities;

/// <summary>
/// "Müəllim qovluğu": Google Drive-dakı hazır materiallar bazasına müddətli giriş. Platformanın öz
/// məhsuludur. Avtomatik ödəniş yoxdur — müddət bitəndə müəllim istəsə yenidən alır.
/// </summary>
public class TeacherFolder
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    /// <summary>Qovluğun içindəkilər, hər sətirdə biri.</summary>
    public string Contents { get; set; } = string.Empty;

    public decimal Price { get; set; }

    /// <summary>Bir ödənişin verdiyi giriş müddəti (gün).</summary>
    public int DurationDays { get; set; } = 30;

    /// <summary>Drive qovluğunun ünvanı. Yalnız girişi aktiv olana göndərilir.</summary>
    public string? DriveUrl { get; set; }

    /// <summary>İstifadə olunmur: qrup linki paylaşılmır, müəllimi qrupa admin əlavə edir. Sütun bazada qalıb.</summary>
    public string? GroupUrl { get; set; }

    /// <summary>Ödəniş edən müəllimin qrupa əlavə olunmaq üçün yazdığı WhatsApp nömrəsi (+994…).</summary>
    public string? ContactPhone { get; set; }

    /// <summary>Qoşulma qaydasını göstərən video (YouTube). Qovluğun səhifəsində hamıya görünür.</summary>
    public string? GuideVideoUrl { get; set; }

    /// <summary>Ana səhifədəki posterin saxlama yolu. İstəyə bağlıdır.</summary>
    public string? PosterPath { get; set; }

    /// <summary>false — qaralama, saytda görünmür və satılmır.</summary>
    public bool IsPublished { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<FolderMembership> Memberships { get; set; } = new List<FolderMembership>();
}

/// <summary>Müəllimin qovluğa girişi. Yeniləyəndə eyni qeydin müddəti uzanır.</summary>
public class FolderMembership
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid FolderId { get; set; }
    public TeacherFolder? Folder { get; set; }

    public Guid UserId { get; set; }
    public ApplicationUser? User { get; set; }

    /// <summary>Drive girişi veriləcək Google hesabı. null — müəllim hələ yazmayıb.</summary>
    public string? DriveEmail { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }

    /// <summary>Bitməyə az qaldığı barədə xəbərdarlıq göndərilib. Müddət uzananda sıfırlanır.</summary>
    public bool ReminderSent { get; set; }

    /// <summary>Müddətin bitdiyi müəllimə və adminə yazılıb. Müddət uzananda sıfırlanır.</summary>
    public bool ExpiryHandled { get; set; }
}
