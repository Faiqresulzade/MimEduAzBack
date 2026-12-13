using System.Text.Json;
using System.Text.Json.Serialization;
using MimeduAz.Application.Common.Interfaces;

namespace MimeduAz.Infrastructure.Ai;

/// <summary>OpenRouter-dən cavabda token sayı və xərci (USD) istəmək üçün: <c>"usage": {"include": true}</c>.</summary>
internal sealed record UsageOption([property: JsonPropertyName("include")] bool Include);

internal static class OpenRouterUsage
{
    public static readonly UsageOption Include = new(true);

    /// <summary>Cavabdakı "usage" (prompt_tokens, completion_tokens, cost) və "model" sahələrini oxuyur.</summary>
    public static AiCallUsage? Read(string payload, string fallbackModel)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            var model = root.TryGetProperty("model", out var m) && m.ValueKind == JsonValueKind.String
                ? m.GetString() ?? fallbackModel
                : fallbackModel;

            if (!root.TryGetProperty("usage", out var usage) || usage.ValueKind != JsonValueKind.Object)
            {
                return new AiCallUsage(model, 0, 0, null);
            }

            static int Int(JsonElement e, string name) =>
                e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : 0;

            decimal? cost = usage.TryGetProperty("cost", out var c) && c.ValueKind == JsonValueKind.Number
                            && c.TryGetDecimal(out var d)
                ? d
                : null;

            return new AiCallUsage(model, Int(usage, "prompt_tokens"), Int(usage, "completion_tokens"), cost);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
