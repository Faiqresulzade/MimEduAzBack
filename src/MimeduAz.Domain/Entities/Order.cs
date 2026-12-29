using MimeduAz.Domain.Enums;

namespace MimeduAz.Domain.Entities;

/// <summary>
/// Sifariş. Pulsuz səbət dərhal <see cref="OrderStatus.Paid"/> olur; ödənişli sifariş
/// <see cref="OrderStatus.Pending"/> yaradılır və AzeriCard təsdiqindən sonra ödənilmiş sayılır.
/// Kart məlumatı (PAN, CVC) heç vaxt saxlanmır — yalnız bankın qaytardığı maskalı nömrə.
/// </summary>
public class Order
{
    /// <summary>
    /// Adminin sildiyi sınaq sifarişinin <see cref="PaymentResult"/> nişanı: bazada Cancelled kimi qalır,
    /// admin siyahısında göstərilmir.
    /// </summary>
    public const string DemoMarker = "Sınaq sifarişi (real ödəniş olmayıb)";

    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>İnsan-oxunaqlı unikal kod, məs. "MIM-7113".</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// AzeriCard-a göndərilən ORDER: yalnız rəqəm, 6–32 simvol, unikal.
    /// Pulsuz sifarişlərdə null.
    /// </summary>
    public string? PaymentNumber { get; set; }

    public Guid? UserId { get; set; }
    public ApplicationUser? User { get; set; }

    /// <summary>Sifariş anındakı ad snapshot-ı. Login olmayıbsa "Qonaq".</summary>
    public string CustomerName { get; set; } = string.Empty;

    public decimal TotalAmount { get; set; }

    /// <summary>Platformanın komissiya payı (ödənişli resurslardan).</summary>
    public decimal CommissionAmount { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.Pending;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PaidAt { get; set; }

    /// <summary>Bankın cavabından: maskalı kart (məs. 416973******5678), RRN, INT_REF, təsdiq kodu.</summary>
    public string? CardMask { get; set; }
    public string? Rrn { get; set; }
    public string? IntRef { get; set; }
    public string? ApprovalCode { get; set; }

    /// <summary>Bankın son cavab kodu (ACTION/RC) — uğursuz ödənişin səbəbi üçün.</summary>
    public string? PaymentResult { get; set; }

    /// <summary>Alıcının ödənişdən əvvəl şərtlərlə razılaşdığı an və şərtlərin versiyası.</summary>
    public DateTime? TermsAcceptedAt { get; set; }
    public string? TermsVersion { get; set; }

    /// <summary>İstifadə olunmur, həmişə 0: çatdırılma kitabın qiymətinə daxildir. Sütun bazada qalıb.</summary>
    public decimal DeliveryAmount { get; set; }

    /// <summary>Kitabın göndəriləcəyi ünvan. Kitabsız sifarişdə hamısı null.</summary>
    public string? ShippingName { get; set; }
    public string? ShippingPhone { get; set; }
    public string? ShippingRegion { get; set; }
    public string? ShippingAddress { get; set; }
    public string? ShippingPostalCode { get; set; }

    /// <summary>Kitabın poçta verildiyi an və poçtun izləmə kodu.</summary>
    public DateTime? ShippedAt { get; set; }
    public string? TrackingCode { get; set; }

    /// <summary>Hesab silinəndə ünvan da silinir. Göndərilməmiş ödənilmiş kitabın ünvanı göndərilənə qədər qalır.</summary>
    public void ClearShippingPersonalData()
    {
        if (ShippingName is null) return;
        ShippingName = "Silinmiş istifadəçi";
        ShippingPhone = null;
        ShippingAddress = null;
        ShippingPostalCode = null;
    }

    /// <summary>
    /// Bankdan keçməyən "ödənilmiş" sifariş (köhnə demo checkout). Bankdan keçəndə həmişə PaymentNumber var,
    /// pulsuz sifarişin məbləği isə 0-dır.
    /// </summary>
    public bool IsDemo =>
        Status == OrderStatus.Paid && TotalAmount > 0 && PaymentNumber is null && Rrn is null && IntRef is null;

    public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();
}
