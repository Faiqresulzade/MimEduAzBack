namespace MimeduAz.Domain.Entities;

/// <summary>
/// Sertifikatdakı möhür və imza şəkilləri (tək sətir, Id = 1). Admin paneldən yüklənir.
/// Repo publikdir — bu şəkillər heç vaxt koda əlavə edilmir və ayrıca ünvanla verilmir.
/// </summary>
public class CertificateSeal
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;
    public byte[]? Stamp { get; set; }
    public byte[]? Signature { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
