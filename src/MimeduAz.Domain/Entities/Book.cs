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

    public decimal Price { get; set; }

    /// <summary>Kitab tək göndəriləndə çatdırılma haqqı (poçt rüsumu).</summary>
    public decimal DeliveryFee { get; set; }

    /// <summary>Kitab eyni bağlamada başqa kitabla gedəndə əlavə olunan çatdırılma haqqı.</summary>
    public decimal ExtraDeliveryFee { get; set; }

    /// <summary>Üz qabığının saxlama yolu. İstəyə bağlıdır.</summary>
    public string? CoverPath { get; set; }

    /// <summary>false — qaralama, saytda görünmür və satılmır.</summary>
    public bool IsPublished { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
