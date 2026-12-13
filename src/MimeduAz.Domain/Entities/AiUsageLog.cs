using MimeduAz.Domain.Enums;

namespace MimeduAz.Domain.Entities;

/// <summary>
/// AI-a göndərilmiş hər sorğunun qeydi: kim, hansı funksiya, model, token və xərc.
/// Uğursuz sorğular da yazılır (xərci ola bilər), amma müəllimin limitindən yalnız uğurlular sayılır.
/// Şəkil və ya mətn saxlanmır.
/// </summary>
public class AiUsageLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? UserId { get; set; }
    public ApplicationUser? User { get; set; }
    public AiFeature Feature { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public bool Success { get; set; }
    public string Model { get; set; } = string.Empty;
    public int PromptTokens { get; set; }
    public int CompletionTokens { get; set; }

    /// <summary>Xərc (USD). OpenRouter qaytarıbsa dəqiqdir, yoxsa token qiymətinə görə təxminidir.</summary>
    public decimal CostUsd { get; set; }
    public bool CostEstimated { get; set; }
    public int Images { get; set; }
}
