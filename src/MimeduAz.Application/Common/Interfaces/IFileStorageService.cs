namespace MimeduAz.Application.Common.Interfaces;

/// <summary>Brauzerə veriləcək saxlanmış fayl (məzmun + istifadəçiyə göstərilən ad).</summary>
public sealed record StoredFile(Stream Content, string FileName);

/// <summary>
/// Fayl saxlama abstraksiyası. Hazırda local disk implementasiyası var,
/// gələcəkdə S3/Azure Blob implementasiyası bu interfeysi əvəz edə bilər.
/// </summary>
public interface IFileStorageService
{
    /// <summary>
    /// Faylı saxlayır və sonradan oxumaq üçün nisbi yolu qaytarır.
    /// <paramref name="folder"/> verilsə fayl default qovluq əvəzinə orada saxlanılır
    /// (məs. sınaq sual şəkilləri resurs fayllarından ayrı qovluqda qalır).
    /// </summary>
    Task<string> SaveAsync(Stream fileStream, string fileName, CancellationToken ct, string? folder = null);

    Task<Stream> GetAsync(string filePath, CancellationToken ct);

    Task DeleteAsync(string filePath, CancellationToken ct);

    /// <summary>Faylın publik olaraq əlçatan URL-i (local rejimdə statik fayl yolu).</summary>
    string GetPublicUrl(string filePath);
}

public static class FileStorageExtensions
{
    /// <summary>
    /// Fayl saxlamada həqiqətən varmı. 2026-cı ilin noyabrına qədər yüklənən fayllar serverin
    /// müvəqqəti diskində itib — bazada qeyd var, fayl yoxdur. Məzmun oxunmur, yalnız açılıb bağlanır.
    /// </summary>
    public static async Task<bool> ExistsAsync(this IFileStorageService files, string? path, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            await using var stream = await files.GetAsync(path, ct);
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
    }
}
