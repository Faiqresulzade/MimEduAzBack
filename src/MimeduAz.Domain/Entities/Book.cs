namespace MimeduAz.Domain.Entities;

/// <summary>Çap kitabı. Platformanın öz məhsuludur, alıcıya poçtla göndərilir.</summary>
public class Book
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Title { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    /// <summary>Kitabın içindəkilər, hər sətirdə biri.</summary>
    public string Contents { get; set; } = string.Empty;

    /// <summary>Çatdırılma daxil.</summary>
    public decimal Price { get; set; }

    /// <summary>İstifadə olunmur, həmişə 0: çatdırılma qiymətə daxildir. Sütunlar bazada qalıb.</summary>
    public decimal DeliveryFee { get; set; }
    public decimal ExtraDeliveryFee { get; set; }

    /// <summary>Üz qabığının saxlama yolu. İstəyə bağlıdır.</summary>
    public string? CoverPath { get; set; }

    /// <summary>false — qaralama, saytda görünmür və satılmır.</summary>
    public bool IsPublished { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
