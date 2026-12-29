using MimeduAz.Domain.Enums;

namespace MimeduAz.Domain.Entities;

/// <summary>Səbətdəki bir məhsul (resurs və ya təlim).</summary>
public class CartItem
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid CartId { get; set; }
    public Cart? Cart { get; set; }

    public CatalogItemType ItemType { get; set; }

    /// <summary><see cref="Resource"/>.Id və ya <see cref="Training"/>.Id.</summary>
    public Guid ItemId { get; set; }

    /// <summary>Səbətə əlavə olunduğu andakı qiymət (bir ədəd üçün).</summary>
    public decimal Price { get; set; }

    /// <summary>Say. Yalnız kitabda 1-dən çox ola bilər.</summary>
    public int Quantity { get; set; } = 1;

    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
}
