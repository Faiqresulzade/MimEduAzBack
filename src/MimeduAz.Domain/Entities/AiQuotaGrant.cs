using MimeduAz.Domain.Enums;

namespace MimeduAz.Domain.Entities;

/// <summary>
/// Admin tərəfindən müəllimə verilən əlavə limit (məs. ödəniş edən müəllimə +100 açıq sual yoxlaması).
/// Aylıq funksiyalarda yalnız verildiyi ay üçün keçərlidir (<see cref="PeriodStart"/>), ümumi limitli
/// funksiyalarda isə daimidir (<see cref="PeriodStart"/> = null).
/// </summary>
public class AiQuotaGrant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public ApplicationUser? User { get; set; }
    public AiFeature Feature { get; set; }
    public int Amount { get; set; }
    public DateTime? PeriodStart { get; set; }
    public string Note { get; set; } = string.Empty;
    public Guid? GrantedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
