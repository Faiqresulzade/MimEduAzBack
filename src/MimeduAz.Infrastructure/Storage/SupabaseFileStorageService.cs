using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Options;

namespace MimeduAz.Infrastructure.Storage;

/// <summary>
/// Faylları Supabase Storage-in private bucket-ində saxlayır (REST API, service_role açarı ilə).
/// Fayllar brauzerə birbaşa yox, API-nin <c>/uploads/...</c> endpoint-i vasitəsilə verilir —
/// ona görə ünvanlar lokal rejimlə eynidir və bazadakı yollar dəyişmir.
/// </summary>
public sealed class SupabaseFileStorageService : IFileStorageService
{
    private readonly HttpClient _http;
    private readonly SupabaseStorageOptions _options;
    private readonly FileStorageOptions _fileOptions;
    private readonly ILogger<SupabaseFileStorageService> _logger;

    public SupabaseFileStorageService(
        HttpClient http,
        IOptions<SupabaseStorageOptions> options,
        IOptions<FileStorageOptions> fileOptions,
        ILogger<SupabaseFileStorageService> logger)
    {
        _http = http;
        _options = options.Value;
        _fileOptions = fileOptions.Value;
        _logger = logger;
    }

    public async Task<string> SaveAsync(Stream fileStream, string fileName, CancellationToken ct, string? folder = null)
    {
        var key = StorageKeys.Build(string.IsNullOrWhiteSpace(folder) ? _fileOptions.RootPath : folder, fileName);

        using var content = new StreamContent(fileStream);
        content.Headers.ContentType = new MediaTypeHeaderValue(GetContentType(key));

        using var request = new HttpRequestMessage(HttpMethod.Post, ObjectUrl(key)) { Content = content };
        request.Headers.Add("x-upsert", "false");

        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            _logger.LogError("Supabase yükləmə xətası {Status}: {Body}", (int)response.StatusCode, body);
            throw new InvalidOperationException("Fayl yadda saxlanmadı. Bir az sonra yenidən cəhd edin.");
        }

        _logger.LogInformation("Fayl Supabase-də saxlanıldı: {Key}", key);
        return key;
    }

    public async Task<Stream> GetAsync(string filePath, CancellationToken ct)
    {
        var key = StorageKeys.Normalize(filePath);
        var response = await _http.GetAsync(ObjectUrl(key), HttpCompletionOption.ResponseHeadersRead, ct);

        if (response.IsSuccessStatusCode)
        {
            // Stream bağlananda cavab da buraxılır — fayl yaddaşa tam yüklənmir.
            return new ResponseStream(await response.Content.ReadAsStreamAsync(ct), response);
        }

        var status = response.StatusCode;
        response.Dispose();

        // Supabase olmayan obyekt üçün 400 ("not_found") da qaytarır.
        if (status is HttpStatusCode.NotFound or HttpStatusCode.BadRequest)
        {
            throw new FileNotFoundException("Fayl tapılmadı.", filePath);
        }

        _logger.LogError("Supabase oxuma xətası {Status} — {Key}", (int)status, key);
        throw new InvalidOperationException("Fayl oxunmadı. Bir az sonra yenidən cəhd edin.");
    }

    public async Task DeleteAsync(string filePath, CancellationToken ct)
    {
        var key = StorageKeys.Normalize(filePath);
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{BaseUrl}/object/{_options.Bucket}")
        {
            Content = JsonContent.Create(new { prefixes = new[] { key } })
        };

        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            // Silinməyən fayl istifadəçi əməliyyatını dayandırmamalıdır — yalnız qeyd olunur.
            _logger.LogWarning("Supabase silmə xətası {Status} — {Key}", (int)response.StatusCode, key);
        }
    }

    public string GetPublicUrl(string filePath) => "/" + StorageKeys.Normalize(filePath);

    /// <summary>Bucket yoxdursa yaradır (private). Tətbiq açılanda bir dəfə çağırılır.</summary>
    public async Task EnsureBucketAsync(CancellationToken ct)
    {
        using var check = await _http.GetAsync($"{BaseUrl}/bucket/{_options.Bucket}", ct);
        if (check.IsSuccessStatusCode)
        {
            return;
        }

        using var create = await _http.PostAsJsonAsync(
            $"{BaseUrl}/bucket",
            new { id = _options.Bucket, name = _options.Bucket, @public = false },
            ct);

        if (create.IsSuccessStatusCode)
        {
            _logger.LogInformation("Supabase bucket yaradıldı: {Bucket}", _options.Bucket);
        }
        else
        {
            _logger.LogError(
                "Supabase bucket yaradılmadı ({Status}): {Body}",
                (int)create.StatusCode, await create.Content.ReadAsStringAsync(ct));
        }
    }

    public static string GetContentType(string path) => StorageKeys.ContentType(path);

    private string BaseUrl => _options.Url.TrimEnd('/') + "/storage/v1";

    private string ObjectUrl(string key) =>
        $"{BaseUrl}/object/{_options.Bucket}/{string.Join('/', key.Split('/').Select(Uri.EscapeDataString))}";

    /// <summary>HTTP cavabının ömrünü onun stream-inə bağlayır.</summary>
    private sealed class ResponseStream(Stream inner, HttpResponseMessage response) : Stream
    {
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => response.Content.Headers.ContentLength ?? throw new NotSupportedException();
        public override long Position { get => inner.Position; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => inner.ReadAsync(buffer, ct);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) => inner.ReadAsync(buffer, offset, count, ct);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
                response.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
