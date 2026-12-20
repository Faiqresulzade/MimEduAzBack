namespace MimeduAz.Application.Common.Interfaces;

/// <summary>
/// Poster şəklini sayt üçün yüngülləşdirir: uzun tərəfi ən çox 1200 px, WEBP. Telefonun brauzeri
/// sıxa bilməsə belə (iPhone), saytda ağır fayl qalmasın.
/// </summary>
public interface IPosterImageProcessor
{
    /// <summary>Sıxılmış şəkil (".webp"). Şəkil oxunmasa null — onda orijinal saxlanılır.</summary>
    Task<MemoryStream?> CompressAsync(Stream source, CancellationToken ct);
}
