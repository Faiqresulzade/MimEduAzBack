namespace MimeduAz.Domain.Entities;

/// <summary>
/// Müəllimin KSQ təhlili sənədi üçün məlumatları: məktəb, müəllimin adı, siniflərdəki şagird sayı.
/// Hər müəllimə bir sətir.
/// </summary>
public class KsqProfile
{
    public Guid UserId { get; set; }
    public ApplicationUser? User { get; set; }

    public string School { get; set; } = string.Empty;

    public string Teacher { get; set; } = string.Empty;

    /// <summary>Sinif → sinifdəki ümumi şagird sayı ("iştirak etməyənlər" bundan hesablanır).</summary>
    public List<KsqClassSize> ClassSizes { get; set; } = new();

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public sealed record KsqClassSize
{
    public string Sinif { get; set; } = string.Empty;
    public int Count { get; set; }
}
