using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Options;

namespace MimeduAz.Infrastructure.Ai;

/// <summary>
/// KSQ köməkçi sorğuları üçün OpenRouter müştərisi (kart oxuma ilə eyni model — <c>OpenRouter:VisionModel</c>).
/// Şəkillər yalnız sorğu gövdəsində (base64) gedir; loga yalnız model, status və müddət yazılır.
/// </summary>
public sealed partial class OpenRouterKsqAiClient : IKsqAiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _http;
    private readonly OpenRouterOptions _options;
    private readonly ILogger<OpenRouterKsqAiClient> _logger;
    private readonly IAiUsageTracker _tracker;

    public OpenRouterKsqAiClient(
        HttpClient http,
        IOptions<OpenRouterOptions> options,
        ILogger<OpenRouterKsqAiClient> logger,
        IAiUsageTracker tracker)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
        _tracker = tracker;
    }

    public async Task<string> CompleteJsonAsync(
        string prompt,
        IReadOnlyList<KsqAiImage> images,
        int maxTokens,
        int timeoutSeconds,
        CancellationToken ct)
    {
        if (!_options.IsConfigured)
        {
            throw ExternalServiceException.Unavailable("Avtomatik oxuma hələ qurulmayıb. Məlumatları əl ilə daxil edin.");
        }

        var fallbacks = _options.FallbackModels
            .Where(m => !string.IsNullOrWhiteSpace(m) && m != _options.VisionModel)
            .ToList();

        var parts = new List<object> { new TextPart("text", prompt) };
        parts.AddRange(images.Select(image => (object)new ImagePart(
            "image_url",
            new ImageUrl($"data:{image.ContentType};base64,{Convert.ToBase64String(image.Data)}"))));

        var body = new ChatRequest(
            _options.VisionModel,
            fallbacks.Count > 0 ? fallbacks.Prepend(_options.VisionModel).ToList() : null,
            new[] { new ChatMessage("user", parts) },
            Temperature: 0,
            MaxTokens: maxTokens,
            ResponseFormat: new ResponseFormat("json_object"),
            Usage: OpenRouterUsage.Include);

        using var request = new HttpRequestMessage(HttpMethod.Post, "chat/completions")
        {
            Content = JsonContent.Create(body, options: JsonOptions)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);
        request.Headers.TryAddWithoutValidation("HTTP-Referer", _options.SiteUrl);
        request.Headers.TryAddWithoutValidation("X-Title", _options.AppName);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        var started = DateTime.UtcNow;
        string payload;

        try
        {
            // Bu andan xərc yarana bilər — kvota xidməti uğursuz sorğunu da xərc qeydinə yazır.
            _tracker.MarkSent();
            using var response = await _http.SendAsync(request, timeout.Token);
            payload = await response.Content.ReadAsStringAsync(timeout.Token);

            var usage = OpenRouterUsage.Read(payload, _options.VisionModel);
            if (usage is not null)
            {
                _tracker.Record(usage);
            }

            _logger.LogInformation(
                "KSQ AI sorğusu: model {Model}, {Images} şəkil, status {Status}, {Elapsed} ms",
                ReadModel(payload) ?? _options.VisionModel,
                images.Count,
                (int)response.StatusCode,
                (int)(DateTime.UtcNow - started).TotalMilliseconds);

            if (!response.IsSuccessStatusCode)
            {
                throw UpstreamError((int)response.StatusCode, payload);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning("KSQ AI sorğusu {Seconds} saniyəyə tamamlanmadı.", timeoutSeconds);
            throw ExternalServiceException.Timeout("AI vaxtında cavab vermədi. Yenidən cəhd edin.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning("OpenRouter-ə qoşulmaq alınmadı: {Error}", ex.Message);
            throw ExternalServiceException.BadGateway("AI xidmətinə qoşulmaq alınmadı. Bir az sonra yenidən cəhd edin.");
        }

        var json = ExtractJsonObject(ExtractContent(payload));
        if (json is null)
        {
            _logger.LogWarning("KSQ AI: modelin cavabı JSON kimi oxunmadı.");
            throw ExternalServiceException.BadGateway("AI cavabı anlaşılmadı. Daha aydın şəkil ilə yenidən cəhd edin.");
        }

        return json;
    }

    /// <summary>
    /// Model bəzən JSON-u ```json blokuna salır və ya əvvəlinə izah yazır — ilk "{" ilə son "}" arası götürülür
    /// və düzgün JSON obyekt olduğu yoxlanılır.
    /// </summary>
    public static string? ExtractJsonObject(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        var start = content.IndexOf('{');
        var end = content.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return null;
        }

        var candidate = content[start..(end + 1)];
        return AsObject(candidate) ?? AsObject(LooseBackslash().Replace(candidate, m => m.Value.Length == 1 ? @"\\" : m.Value));
    }

    /// <summary>LaTeX-də ikiləşdirilməmiş tərs xətt (<c>\sqrt</c>) JSON-u sındırır — yalnız belə halda düzəldilir.</summary>
    [GeneratedRegex(@"\\(?:[""\\/bfnrt]|u[0-9a-fA-F]{4})|\\")]
    private static partial Regex LooseBackslash();

    private static string? AsObject(string candidate)
    {
        try
        {
            using var document = JsonDocument.Parse(candidate);
            return document.RootElement.ValueKind == JsonValueKind.Object ? candidate : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private ExternalServiceException UpstreamError(int status, string payload)
    {
        _logger.LogWarning("OpenRouter xətası {Status}: {Message}", status, TryReadErrorMessage(payload) ?? "(mesaj yoxdur)");

        return status switch
        {
            401 or 403 => ExternalServiceException.Unavailable("AI xidmətinin açarı etibarsızdır. Administratora müraciət edin."),
            402 => ExternalServiceException.Unavailable("AI xidmətinin balansı bitib. Administratora müraciət edin."),
            413 => ExternalServiceException.BadGateway("Şəkillər çox böyükdür. Daha az səhifə ilə cəhd edin."),
            429 => ExternalServiceException.BadGateway("AI xidməti hazırda çox yüklüdür. Bir az sonra yenidən cəhd edin."),
            _ => ExternalServiceException.BadGateway("AI xidməti xəta qaytardı. Yenidən cəhd edin.")
        };
    }

    private static string? ExtractContent(string payload)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            var choices = document.RootElement.GetProperty("choices");
            if (choices.GetArrayLength() == 0)
            {
                return null;
            }

            var content = choices[0].GetProperty("message").GetProperty("content");
            return content.ValueKind == JsonValueKind.String ? content.GetString() : null;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? ReadModel(string payload)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            return document.RootElement.TryGetProperty("model", out var model) ? model.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? TryReadErrorMessage(string payload)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            return document.RootElement.TryGetProperty("error", out var error)
                   && error.TryGetProperty("message", out var message)
                ? message.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record ChatRequest(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("models")] IReadOnlyList<string>? Models,
        [property: JsonPropertyName("messages")] IReadOnlyList<ChatMessage> Messages,
        [property: JsonPropertyName("temperature")] double Temperature,
        [property: JsonPropertyName("max_tokens")] int MaxTokens,
        [property: JsonPropertyName("response_format")] ResponseFormat ResponseFormat,
        [property: JsonPropertyName("usage")] UsageOption? Usage = null);

    private sealed record ChatMessage(
        [property: JsonPropertyName("role")] string Role,
        [property: JsonPropertyName("content")] IReadOnlyList<object> Content);

    private sealed record TextPart(
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("text")] string Text);

    private sealed record ImagePart(
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("image_url")] ImageUrl ImageUrl);

    private sealed record ImageUrl([property: JsonPropertyName("url")] string Url);

    private sealed record ResponseFormat([property: JsonPropertyName("type")] string Type);
}
