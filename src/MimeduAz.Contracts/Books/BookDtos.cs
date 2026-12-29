using MimeduAz.Contracts.Orders;

namespace MimeduAz.Contracts.Books;

public sealed record BookDto(
    Guid Id,
    string Title,
    string Subject,
    string Description,
    IReadOnlyList<string> Contents,
    decimal Price,
    decimal DeliveryFee,
    /// <summary>Eyni bağlamada başqa kitabla gedəndə əlavə olunan çatdırılma haqqı.</summary>
    decimal ExtraDeliveryFee,
    string? CoverUrl,
    bool IsPublished);

public sealed class SaveBookRequest
{
    public string Title { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<string> Contents { get; set; } = new();
    public decimal Price { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal ExtraDeliveryFee { get; set; }
    public bool IsPublished { get; set; }
}

/// <summary>Üz qabığı yükləmə modeli (ASP.NET tiplərindən asılı deyil).</summary>
public sealed record BookCoverUpload(Stream Content, string FileName, long Length);

/// <summary>Admin üçün poçtla göndəriləcək sifariş. Yalnız kitab sətirləri.</summary>
public sealed record BookOrderDto(
    Guid Id,
    string Code,
    DateTime? PaidAt,
    IReadOnlyList<OrderItemDto> Books,
    decimal DeliveryAmount,
    ShippingDto Shipping,
    DateTime? ShippedAt,
    string? TrackingCode);

public sealed class ShipBookOrderRequest
{
    /// <summary>Poçtun verdiyi izləmə kodu. İstəyə bağlıdır.</summary>
    public string? TrackingCode { get; set; }
}
