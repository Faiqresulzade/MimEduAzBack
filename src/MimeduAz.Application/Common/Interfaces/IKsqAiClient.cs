namespace MimeduAz.Application.Common.Interfaces;

/// <summary>AI-a göndərilən şəkil. Yalnız yaddaşda saxlanır — diskə, bazaya və ya loga yazılmır.</summary>
public sealed record KsqAiImage(byte[] Data, string ContentType);

/// <summary>
/// KSQ köməkçi AI sorğuları (açar çıxarma, sual həlli, meyar, açıq sual ballama, standartlar).
/// Cavab — modelin qaytardığı JSON obyektin mətni (yoxlanmış, düzgün JSON).
/// </summary>
public interface IKsqAiClient
{
    Task<string> CompleteJsonAsync(
        string prompt,
        IReadOnlyList<KsqAiImage> images,
        int maxTokens,
        int timeoutSeconds,
        CancellationToken ct);
}
