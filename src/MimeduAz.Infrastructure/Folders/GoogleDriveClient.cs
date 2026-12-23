using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Responses;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Options;

namespace MimeduAz.Infrastructure.Folders;

/// <summary>
/// Drive API v3 (REST) — yalnız oxuma, xidmət hesabı ilə. Metadata qısa müddət yaddaşda saxlanılır ki,
/// qovluqlar arasında gəzəndə Drive-a hər dəfə eyni sorğu getməsin.
/// </summary>
public sealed class GoogleDriveClient : IDriveClient
{
    private const string Api = "https://www.googleapis.com/drive/v3/files";
    private const string Fields = "id,name,mimeType,size,parents,modifiedTime,shortcutDetails";
    private static readonly TimeSpan MetaTtl = TimeSpan.FromMinutes(3);

    private readonly HttpClient _http;
    private readonly IMemoryCache _cache;
    private readonly ILogger<GoogleDriveClient> _logger;
    private readonly GoogleDriveOptions _options;
    private readonly ITokenAccess? _token;

    public GoogleDriveClient(
        HttpClient http, IMemoryCache cache, IOptions<GoogleDriveOptions> options, ILogger<GoogleDriveClient> logger)
    {
        _http = http;
        _cache = cache;
        _logger = logger;
        _options = options.Value;

        if (_options.IsConfigured)
        {
            try
            {
                var json = NormalizeJson(_options.ServiceAccountJson!);
                using var doc = JsonDocument.Parse(json);
                var email = doc.RootElement.TryGetProperty("client_email", out var e) ? e.GetString() : null;
                var credential = CredentialFactory
                    .FromJson<ServiceAccountCredential>(json)
                    .ToGoogleCredential()
                    .CreateScoped("https://www.googleapis.com/auth/drive.readonly");
                ServiceAccountEmail = email;
                _token = credential;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "GoogleDrive:ServiceAccountJson oxunmadı — qovluq sənədləri söndürülüb.");
                ConfigProblem = "Drive açarı serverdə var, amma oxunmur. JSON faylının mətni Render-ə bütöv " +
                                "({ işarəsindən } işarəsinə qədər) köçürülməlidir.";
            }
        }
    }

    public bool IsConfigured => _token is not null;
    public string? ServiceAccountEmail { get; }
    public string? ConfigProblem { get; }

    /// <summary>Panelə yapışdırılan açar: JSON-un özü və ya (sətir problemi olmasın deyə) base64 forması.</summary>
    private static string NormalizeJson(string raw)
    {
        var text = raw.Trim().TrimStart('\uFEFF');
        return text.StartsWith('{') ? text : Encoding.UTF8.GetString(Convert.FromBase64String(text)).TrimStart('\uFEFF');
    }

    public async Task<DriveItem?> GetAsync(string id, CancellationToken ct)
    {
        if (!SafeId(id)) return null;
        var key = "drive:meta:" + id;
        if (_cache.TryGetValue(key, out DriveItem? cached)) return cached;

        using var response = await SendAsync($"{Api}/{id}?fields={Fields}&supportsAllDrives=true", ct);
        if (response.StatusCode is HttpStatusCode.NotFound) return null;
        if (response.StatusCode is HttpStatusCode.Forbidden)
        {
            // Drive API söndürülübsə də 403 gəlir — onu "paylaşılmayıb" ilə qarışdırmırıq.
            var body = await response.Content.ReadAsStringAsync(ct);
            if (body.Contains("accessNotConfigured", StringComparison.Ordinal) ||
                body.Contains("SERVICE_DISABLED", StringComparison.Ordinal))
            {
                _logger.LogError("Google Cloud layihəsində Drive API aktiv deyil.");
                throw ExternalServiceException.Unavailable("Google Cloud layihəsində Drive API aktiv edilməyib.");
            }
            if (body.Contains("ateLimitExceeded", StringComparison.Ordinal)) await EnsureOkAsync(response, ct);
            return null;
        }
        await EnsureOkAsync(response, ct);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var item = Parse(doc.RootElement);
        _cache.Set(key, item, MetaTtl);
        return item;
    }

    public async Task<IReadOnlyList<DriveItem>> ListChildrenAsync(string folderId, CancellationToken ct)
    {
        if (!SafeId(folderId)) return Array.Empty<DriveItem>();
        var key = "drive:list:" + folderId;
        if (_cache.TryGetValue(key, out IReadOnlyList<DriveItem>? cached)) return cached!;

        var items = new List<DriveItem>();
        string? pageToken = null;
        var q = Uri.EscapeDataString($"'{folderId}' in parents and trashed = false");
        do
        {
            var url = $"{Api}?q={q}&fields=nextPageToken,files({Fields})&pageSize=1000" +
                      "&supportsAllDrives=true&includeItemsFromAllDrives=true" +
                      (pageToken is null ? "" : "&pageToken=" + Uri.EscapeDataString(pageToken));
            using var response = await SendAsync(url, ct);
            await EnsureOkAsync(response, ct);
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            foreach (var f in doc.RootElement.GetProperty("files").EnumerateArray())
            {
                var item = Parse(f);
                items.Add(item);
                _cache.Set("drive:meta:" + item.Id, item, MetaTtl);
            }
            pageToken = doc.RootElement.TryGetProperty("nextPageToken", out var t) ? t.GetString() : null;
        } while (pageToken is not null);

        _cache.Set(key, (IReadOnlyList<DriveItem>)items, TimeSpan.FromMinutes(1));
        return items;
    }

    public Task<byte[]> DownloadAsync(string id, CancellationToken ct) => SafeId(id)
        ? ReadBytesAsync($"{Api}/{id}?alt=media&supportsAllDrives=true", ct)
        : throw new NotFoundException("Fayl tapılmadı.");

    public Task<byte[]> ExportAsync(string id, string mimeType, CancellationToken ct) => SafeId(id)
        ? ReadBytesAsync($"{Api}/{id}/export?mimeType={Uri.EscapeDataString(mimeType)}", ct)
        : throw new NotFoundException("Fayl tapılmadı.");

    private async Task<byte[]> ReadBytesAsync(string url, CancellationToken ct)
    {
        using var response = await SendAsync(url, ct, HttpCompletionOption.ResponseHeadersRead);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            if (body.Contains("exportSizeLimitExceeded", StringComparison.Ordinal))
            {
                throw new BadRequestException("Google sənədi çevirmək üçün çox böyükdür. Drive-da PDF/Word kimi saxlayın.");
            }
            throw new NotFoundException("Fayl tapılmadı.");
        }
        await EnsureOkAsync(response, ct);

        var limit = _options.MaxFileMb * 1024L * 1024L;
        if (response.Content.Headers.ContentLength > limit)
        {
            throw new BadRequestException($"Fayl çox böyükdür (maks. {_options.MaxFileMb} MB).");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var ms = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, ct)) > 0)
        {
            ms.Write(buffer, 0, read);
            if (ms.Length > limit) throw new BadRequestException($"Fayl çox böyükdür (maks. {_options.MaxFileMb} MB).");
        }
        return ms.ToArray();
    }

    private async Task<HttpResponseMessage> SendAsync(
        string url, CancellationToken ct, HttpCompletionOption option = HttpCompletionOption.ResponseContentRead)
    {
        if (_token is null) throw ExternalServiceException.Unavailable("Drive bağlantısı qurulmayıb.");
        string token;
        try
        {
            token = await _token.GetAccessTokenForRequestAsync(cancellationToken: ct);
        }
        catch (TokenResponseException ex)
        {
            _logger.LogError(ex, "Drive açarını Google qəbul etmədi.");
            throw ExternalServiceException.Unavailable("Drive açarını Google qəbul etmədi: açar silinib və ya ləğv olunub.");
        }
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            return await _http.SendAsync(request, option, ct);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw ExternalServiceException.Timeout("Drive cavab vermədi. Bir az sonra yenidən yoxlayın.");
        }
    }

    private async Task EnsureOkAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return;
        var body = await response.Content.ReadAsStringAsync(ct);
        _logger.LogWarning("Drive API {Status}: {Body}", (int)response.StatusCode, body.Length > 500 ? body[..500] : body);
        throw ExternalServiceException.BadGateway("Drive ilə əlaqədə xəta. Bir az sonra yenidən yoxlayın.");
    }

    private static DriveItem Parse(JsonElement f)
    {
        var parents = f.TryGetProperty("parents", out var p)
            ? p.EnumerateArray().Select(x => x.GetString()!).ToList()
            : new List<string>();
        long? size = f.TryGetProperty("size", out var s) && long.TryParse(s.GetString(), out var n) ? n : null;
        DateTime? modified = f.TryGetProperty("modifiedTime", out var m) && m.TryGetDateTime(out var dt)
            ? dt.ToUniversalTime() : null;
        string? targetId = null, targetMime = null;
        if (f.TryGetProperty("shortcutDetails", out var sc))
        {
            targetId = sc.TryGetProperty("targetId", out var ti) ? ti.GetString() : null;
            targetMime = sc.TryGetProperty("targetMimeType", out var tm) ? tm.GetString() : null;
        }
        return new DriveItem(
            f.GetProperty("id").GetString()!, f.GetProperty("name").GetString() ?? "",
            f.GetProperty("mimeType").GetString() ?? "", size, parents, modified, targetId, targetMime);
    }

    private static bool SafeId(string id) =>
        !string.IsNullOrEmpty(id) && id.Length <= 200 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
