namespace MimeduAz.Application.Common.Options;

/// <summary>
/// Faylların daimi saxlanması (Supabase Storage). Render konteynerinin diski hər restart/deploy-da
/// silinir, ona görə production-da fayllar burada saxlanmalıdır.
/// <see cref="ServiceKey"/> boşdursa fayllar lokal diskdə saxlanılır (development).
/// </summary>
public sealed class SupabaseStorageOptions
{
    public const string SectionName = "SupabaseStorage";

    /// <summary>Layihə ünvanı, məs. https://xxxx.supabase.co</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>service_role açarı — yalnız server-də, heç vaxt frontend-ə və git-ə düşmür.</summary>
    public string ServiceKey { get; set; } = string.Empty;

    /// <summary>Private bucket — fayllar yalnız API vasitəsilə verilir.</summary>
    public string Bucket { get; set; } = "mimedu-files";

    public int TimeoutSeconds { get; set; } = 60;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Url) && !string.IsNullOrWhiteSpace(ServiceKey);
}
