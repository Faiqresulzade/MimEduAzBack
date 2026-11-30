using System.Text;

namespace MimeduAz.Infrastructure.Storage;

/// <summary>
/// Saxlanan faylın nisbi yolu (açarı): <c>{qovluq}/{guid}-{ad}</c>. Ad yalnız ASCII simvollardan
/// ibarət olur — Supabase Storage açarlarında "ə", "ş" kimi hərflərə icazə vermir, URL-lər də
/// sadələşir. İstifadəçiyə göstərilən orijinal ad bazada ayrıca saxlanılır.
/// </summary>
public static class StorageKeys
{
    private const int MaxNameLength = 100;

    private static readonly Dictionary<char, string> Transliteration = new()
    {
        ['ə'] = "e", ['Ə'] = "E", ['ı'] = "i", ['İ'] = "I", ['ş'] = "sh", ['Ş'] = "Sh",
        ['ç'] = "ch", ['Ç'] = "Ch", ['ğ'] = "g", ['Ğ'] = "G", ['ö'] = "o", ['Ö'] = "O",
        ['ü'] = "u", ['Ü'] = "U"
    };

    public static string Build(string folder, string fileName) =>
        $"{folder.Trim('/')}/{Guid.NewGuid()}-{SafeName(fileName)}";

    public static string SafeName(string fileName)
    {
        var name = Path.GetFileName(fileName.Replace('\\', '/'));
        var extension = Path.GetExtension(name).ToLowerInvariant();
        var stem = Path.GetFileNameWithoutExtension(name);

        var builder = new StringBuilder(stem.Length);
        foreach (var c in stem)
        {
            if (Transliteration.TryGetValue(c, out var latin))
            {
                builder.Append(latin);
            }
            else if (char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')
            {
                builder.Append(c);
            }
            else if (builder.Length > 0 && builder[^1] != '_')
            {
                builder.Append('_');
            }
        }

        var cleaned = builder.ToString().Trim('_', '.');
        if (cleaned.Length == 0)
        {
            cleaned = "fayl";
        }

        if (cleaned.Length > MaxNameLength)
        {
            cleaned = cleaned[..MaxNameLength];
        }

        var safeExtension = new string(extension.Where(c => char.IsAsciiLetterOrDigit(c) || c == '.').ToArray());
        return cleaned + safeExtension;
    }

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp"
    };

    public static string ContentType(string path) =>
        ContentTypes.TryGetValue(Path.GetExtension(path), out var type) ? type : "application/octet-stream";

    /// <summary>Yolu normallaşdırır və qovluqdan kənara çıxmağa cəhdi (..) rədd edir.</summary>
    public static string Normalize(string path)
    {
        var normalized = path.Replace('\\', '/').TrimStart('/');
        if (normalized.Length == 0 || normalized.Split('/').Any(s => s is ".." or "."))
        {
            throw new UnauthorizedAccessException("Fayl yolu düzgün deyil.");
        }

        return normalized;
    }
}
