using System.Text.Json;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

/// <summary>Proqram yaratmaq üçün təlim məlumatı (admin formasındakı sahələr).</summary>
public sealed record TrainingSyllabusInput(
    string Name,
    string Description,
    string? Format,
    string? MetaLabel,
    int? DurationHours);

/// <summary>Poster şəkli (istəyə bağlı). Yaddaşda qalır, heç yerdə saxlanmır.</summary>
public sealed record TrainingPosterImage(Stream Content, string ContentType, long Length);

/// <summary>AI-ın təklif etdiyi proqram maddələri. Admin saxlamazdan əvvəl düzəldə bilər.</summary>
public sealed record TrainingSyllabusSuggestion(IReadOnlyList<string> Items, string? Qeyd);

public interface ITrainingSyllabusAiService
{
    Task<TrainingSyllabusSuggestion> SuggestAsync(
        TrainingSyllabusInput input, TrainingPosterImage? poster, CancellationToken ct);
}

/// <summary>
/// Təlimin adı, təsviri və posterinə görə proqram (syllabus) təklif edir.
/// Posterdə mövzular yazılıbsa onlar əsas götürülür; tarix, qiymət, ünvan proqrama düşmür.
/// </summary>
public sealed class TrainingSyllabusAiService : ITrainingSyllabusAiService
{
    public const int MaxItems = 10;
    public const int MaxItemLength = 300;
    public const long MaxPosterBytes = 10 * 1024 * 1024;

    private static readonly string[] AllowedTypes = { "image/jpeg", "image/png", "image/webp" };

    private readonly IKsqAiClient _client;
    private readonly IAiQuotaService _quota;

    public TrainingSyllabusAiService(IKsqAiClient client, IAiQuotaService quota)
    {
        _client = client;
        _quota = quota;
    }

    public async Task<TrainingSyllabusSuggestion> SuggestAsync(
        TrainingSyllabusInput input, TrainingPosterImage? poster, CancellationToken ct)
    {
        var name = input.Name?.Trim() ?? string.Empty;
        var description = input.Description?.Trim() ?? string.Empty;

        if (name.Length < 3 && description.Length < 10 && poster is null)
        {
            throw new ValidationFailedException("name", "Proqram üçün əvvəlcə təlimin adını və təsvirini yazın.");
        }

        if (name.Length > 300 || description.Length > 8000)
        {
            throw new ValidationFailedException("description", "Ad və ya təsvir çox uzundur.");
        }

        var images = new List<KsqAiImage>();
        if (poster is not null)
        {
            var type = poster.ContentType.Split(';')[0].Trim().ToLowerInvariant();
            if (!AllowedTypes.Contains(type))
            {
                throw new ValidationFailedException("poster", "Poster JPG, PNG və ya WEBP olmalıdır.");
            }

            if (poster.Length <= 0 || poster.Length > MaxPosterBytes)
            {
                throw new ValidationFailedException("poster", "Posterin ölçüsü 10 MB-dan çox ola bilməz.");
            }

            using var buffer = new MemoryStream((int)poster.Length);
            await poster.Content.CopyToAsync(buffer, ct);
            images.Add(new KsqAiImage(buffer.ToArray(), type));
        }

        // Admin funksiyasıdır: müəllim limiti yoxdur, amma xərc qeydə düşür və gündəlik ümumi limitə sayılır.
        var json = await _quota.RunAsync(
            AiFeature.Syllabus,
            images.Count,
            () => _client.CompleteJsonAsync(BuildPrompt(input, images.Count > 0), images, 2_000, 90, ct),
            ct);
        return Parse(json);
    }

    public static string BuildPrompt(TrainingSyllabusInput input, bool hasPoster)
    {
        var details = new List<string> { "Name: " + input.Name.Trim() };
        if (!string.IsNullOrWhiteSpace(input.Description)) details.Add("Description: " + input.Description.Trim());
        if (!string.IsNullOrWhiteSpace(input.Format)) details.Add("Format: " + input.Format.Trim());
        if (!string.IsNullOrWhiteSpace(input.MetaLabel)) details.Add("Duration label: " + input.MetaLabel.Trim());
        if (input.DurationHours is > 0) details.Add($"Total hours: {input.DurationHours}");

        return $$"""
            You write the "Proqram" (program / syllabus) section of a teacher-training course page on MIMEDU.AZ, an Azerbaijani platform for teachers.
            Course details entered by the admin:
            {{string.Join("\n", details)}}
            {{(hasPoster ? "The course poster is attached. Read it carefully: if it lists topics, sessions, speakers' themes or what participants will learn, base the program on exactly those." : "No poster is attached.")}}
            Rules:
            - Write 3 to 8 program items, in the order they would be taught or happen at the event.
            - Each item is ONE short line in Azerbaijani (Latin script, correct letters ə ı ö ü ğ ş ç), 3–12 words, no numbering, no emoji, no trailing period.
            - Every item must come from what the name, description or poster actually says this course covers. Do not add topics that are not mentioned or clearly implied.
            - Never put dates, times, prices, addresses, phone numbers, links or registration info into the items.
            - If the event has parts with different speakers (e.g. a psychologist session and a tool presentation), make each part its own item(s).
            Reply with ONLY this JSON: {"items": [string, ...], "qeyd": "short note in Azerbaijani if the information was too thin, or empty string"}
            """;
    }

    public static TrainingSyllabusSuggestion Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            var items = new List<string>();

            if (root.TryGetProperty("items", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var element in list.EnumerateArray())
                {
                    if (element.ValueKind != JsonValueKind.String) continue;
                    var text = element.GetString()!.Trim().TrimEnd('.').Trim();
                    if (text.Length == 0) continue;
                    items.Add(text.Length > MaxItemLength ? text[..MaxItemLength] : text);
                    if (items.Count == MaxItems) break;
                }
            }

            var qeyd = root.TryGetProperty("qeyd", out var note) && note.ValueKind == JsonValueKind.String
                ? note.GetString()?.Trim()
                : null;

            return new TrainingSyllabusSuggestion(items, string.IsNullOrEmpty(qeyd) ? null : qeyd);
        }
        catch (JsonException)
        {
            return new TrainingSyllabusSuggestion(Array.Empty<string>(), "AI cavabı oxunmadı, yenidən cəhd edin.");
        }
    }
}
