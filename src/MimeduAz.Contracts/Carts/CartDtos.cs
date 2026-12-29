using MimeduAz.Domain.Enums;

namespace MimeduAz.Contracts.Carts;

public sealed record CartItemDto(
    Guid Id,
    CatalogItemType ItemType,
    Guid ItemId,
    string Name,
    /// <summary>Sətrin cəmi (say nəzərə alınmaqla).</summary>
    decimal Price,
    DateTime AddedAt,
    int Quantity = 1);

/// <summary>Kitabın səbətdəki sayı.</summary>
public sealed record SetCartQuantityRequest(int Quantity);

public sealed record CartDto(
    Guid Id,
    IReadOnlyList<CartItemDto> Items,
    decimal Total);

public sealed record AddCartItemRequest(CatalogItemType ItemType, Guid ItemId);
