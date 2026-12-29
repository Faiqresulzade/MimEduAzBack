using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace MimeduAz.Application.Services;

/// <summary>
/// Hazırlanmış (izli) faylların qısamüddətli birbaşa linki. iPhone-da Chrome/Google brauzeri yaddaşdakı
/// (blob) faylı saxlamır, adi link isə işləyir. Fayl müvəqqəti qovluqda 10 dəqiqə qalır, link təsadüfi
/// 256 bitlik açardır; server yenidən başlasa link etibarsız olur.
/// </summary>
public sealed class PreparedFiles
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private sealed record Entry(string Path, string FileName, string ContentType, DateTime ExpiresAt);

    private readonly ConcurrentDictionary<string, Entry> _entries = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mimedu-prepared");

    public async Task<string> SaveAsync(byte[] content, string fileName, string contentType, CancellationToken ct)
    {
        RemoveExpired();
        Directory.CreateDirectory(_root);
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var path = Path.Combine(_root, Guid.NewGuid().ToString("N"));
        await File.WriteAllBytesAsync(path, content, ct);
        _entries[token] = new Entry(path, fileName, contentType, DateTime.UtcNow + Lifetime);
        return token;
    }

    /// <summary>Brauzer eyni linki bir neçə dəfə aça bilər (önbaxış, sonra saxlama) — vaxtı bitənə qədər verilir.</summary>
    public (Stream Content, string FileName, string ContentType)? Open(string token)
    {
        if (!_entries.TryGetValue(token, out var e) || e.ExpiresAt <= DateTime.UtcNow || !File.Exists(e.Path))
        {
            return null;
        }
        return (new FileStream(e.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete),
            e.FileName, e.ContentType);
    }

    private void RemoveExpired()
    {
        foreach (var (token, e) in _entries)
        {
            if (e.ExpiresAt > DateTime.UtcNow || !_entries.TryRemove(token, out _)) continue;
            try { File.Delete(e.Path); }
            catch (IOException) { /* hələ oxunur — müvəqqəti qovluq deploy-da təmizlənir */ }
        }
    }
}
