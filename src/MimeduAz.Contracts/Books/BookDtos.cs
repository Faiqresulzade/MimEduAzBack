using MimeduAz.Contracts.Orders;

namespace MimeduAz.Contracts.Books;

public sealed record BookDto(
    Guid Id,
    string Title,
    string Subject,
    string Description,
    IReadOnlyList<string> Contents,
    /// <summary>Çatdırılma daxil.</summary>
    decimal Price,
    string? CoverUrl,
    bool IsPublished);

public sealed class SaveBookRequest
{
    public string Title { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<string> Contents { get; set; } = new();
    public decimal Price { get; set; }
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
    ShippingDto Shipping,
    DateTime? ShippedAt,
    string? TrackingCode);

public sealed class ShipBookOrderRequest
{
    /// <summary>Poçtun verdiyi izləmə kodu. İstəyə bağlıdır.</summary>
    public string? TrackingCode { get; set; }
}
