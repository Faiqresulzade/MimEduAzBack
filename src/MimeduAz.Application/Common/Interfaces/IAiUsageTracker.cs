namespace MimeduAz.Application.Common.Interfaces;

/// <summary>Bir AI çağırışının istifadə məlumatı (OpenRouter cavabından).</summary>
public sealed record AiCallUsage(string Model, int PromptTokens, int CompletionTokens, decimal? CostUsd);

/// <summary>
/// Sorğu (scope) daxilində AI müştərisinin son çağırış haqqında yazdığı məlumat:
/// sorğu həqiqətən göndərildimi və neçə token/xərc oldu. Kvota xidməti bunu qeydə yazır.
/// </summary>
public interface IAiUsageTracker
{
    /// <summary>Sorğu OpenRouter-ə göndərildi (xərc yarana bilər).</summary>
    bool Sent { get; }
    AiCallUsage? Usage { get; }
    void MarkSent();
    void Record(AiCallUsage usage);
    void Reset();
}

public sealed class AiUsageTracker : IAiUsageTracker
{
    public bool Sent { get; private set; }
    public AiCallUsage? Usage { get; private set; }
    public void MarkSent() => Sent = true;
    public void Record(AiCallUsage usage) => Usage = usage;

    public void Reset()
    {
        Sent = false;
        Usage = null;
    }
}
