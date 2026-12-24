using Microsoft.Extensions.Options;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Options;
using MimeduAz.Application.Common.Utilities;
using MimeduAz.Contracts.Exams;
using MimeduAz.Contracts.Trainings;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

/// <summary>Controller-dən gələn fayl (şəkil). Axın yalnız sorğu boyu açıqdır.</summary>
public sealed record KsqUpload(Stream Content, string ContentType, long Length);

/// <summary>Açıq sualın AI ilə ballanması üçün məlumat.</summary>
public sealed record KsqGradeInput(int QuestionNo, decimal MaxPoints, string? Sual, string Meyar, string? Cavab);

/// <summary>
/// KSQ alətinin AI köməkçiləri. Hər metod modelin JSON cavabını olduğu kimi qaytarır
/// (frontend onu artifaktdakı kimi yoxlayıb tətbiq edir). Şəkillər saxlanmır.
/// Limit kart oxuma ilə ortaqdır (dəqiqədə / sutkada).
/// </summary>
public interface IKsqAiService
{
    /// <param name="mode"><c>extract</c> — sənəddəki açarı oxu; <c>solve</c> — sualları özün həll et.</param>
    Task<string> ExtractKeyAsync(string mode, IReadOnlyList<KsqUpload> images, string? text, CancellationToken ct);

    Task<string> ReadCriteriaAsync(IReadOnlyList<KsqUpload> images, int questionNo, decimal maxPoints, CancellationToken ct);

    Task<string> GradeOpenAsync(IReadOnlyList<KsqUpload> images, KsqGradeInput input, CancellationToken ct);

    Task<string> ReadStandardsAsync(IReadOnlyList<KsqUpload> images, string? text, CancellationToken ct);

    /// <summary>Müəllimin yoxladığı sinif siyahısını (kim hansı sualı səhv edib) şəkildən oxuyur.</summary>
    Task<string> ReadClassResultsAsync(IReadOnlyList<KsqUpload> images, int closedCount, int openCount, CancellationToken ct);

    /// <summary>Hazır testin (səhifə şəkilləri və/və ya Word mətni) qapalı suallarını sınaq üçün oxuyur.</summary>
    Task<ExamImportDto> ReadExamAsync(IReadOnlyList<KsqUpload> images, string? text, bool includeWritten, bool passages, CancellationToken ct);

    /// <summary>
    /// Təlimin yekun imtahanı üçün suallar yaradır: təlimin proqramından və (varsa) materialından. Yalnız admin.
    /// </summary>
    Task<ExamImportDto> WriteTrainingExamAsync(
        TrainingDetailDto training, IReadOnlyList<KsqUpload> images, string? text, CancellationToken ct);
}

public sealed class KsqAiService : IKsqAiService
{
    public const int MaxTextLength = 80_000;

    private static readonly string[] AllowedImageTypes = { "image/jpeg", "image/png", "image/webp" };

    private readonly IKsqAiClient _client;
    private readonly ICurrentUserService _currentUser;
    private readonly IKsqScanRateLimiter _rateLimiter;
    private readonly KsqOptions _options;
    private readonly IAiQuotaService _quota;
    private readonly int _maxImages;
    private readonly int _maxExamImages;

    public KsqAiService(
        IKsqAiClient client,
        ICurrentUserService currentUser,
        IKsqScanRateLimiter rateLimiter,
        IOptions<KsqOptions> options,
        IAiQuotaService quota,
        IOptions<AiLimitsOptions> limits)
    {
        _client = client;
        _currentUser = currentUser;
        _rateLimiter = rateLimiter;
        _options = options.Value;
        _quota = quota;
        _maxImages = Math.Max(1, limits.Value.MaxImagesPerRequest);
        _maxExamImages = Math.Max(1, limits.Value.MaxExamImportImages);
    }

    public async Task<string> ExtractKeyAsync(
        string mode, IReadOnlyList<KsqUpload> images, string? text, CancellationToken ct)
    {
        var solve = string.Equals(mode?.Trim(), "solve", StringComparison.OrdinalIgnoreCase);
        if (!solve && !string.Equals(mode?.Trim(), "extract", StringComparison.OrdinalIgnoreCase))
        {
            throw new ValidationFailedException("mode", "Rejim \"extract\" və ya \"solve\" olmalıdır.");
        }

        var cleanText = CleanText(text);
        var files = await ReadImagesAsync(images, allowEmpty: cleanText is not null, ct);

        var prompt = solve
            ? KsqAiPrompts.Solve(KsqAiPrompts.Source(files.Count, cleanText is not null))
            : KsqAiPrompts.Key(KsqAiPrompts.Source(files.Count, cleanText is not null));

        if (cleanText is not null)
        {
            prompt += "\n\n---\n" + cleanText;
        }

        // Həll daha uzun çəkir və daha uzun cavab yazır.
        return await _quota.RunAsync(
            solve ? AiFeature.Solve : AiFeature.KeyExtract,
            files.Count,
            () => _client.CompleteJsonAsync(prompt, files, solve ? 12_000 : 8_000, solve ? 170 : 120, ct),
            ct);
    }

    public async Task<string> ReadCriteriaAsync(
        IReadOnlyList<KsqUpload> images, int questionNo, decimal maxPoints, CancellationToken ct)
    {
        ValidateQuestion(questionNo, maxPoints);
        var files = await ReadImagesAsync(images, allowEmpty: false, ct);

        return await _quota.RunAsync(
            AiFeature.Criteria,
            files.Count,
            () => _client.CompleteJsonAsync(KsqAiPrompts.Criteria(questionNo, maxPoints, files.Count), files, 3_000, 90, ct),
            ct);
    }

    public async Task<string> GradeOpenAsync(
        IReadOnlyList<KsqUpload> images, KsqGradeInput input, CancellationToken ct)
    {
        ValidateQuestion(input.QuestionNo, input.MaxPoints);

        if (string.IsNullOrWhiteSpace(input.Meyar))
        {
            throw new ValidationFailedException("meyar", "Bu sualın meyarı daxil edilməyib.");
        }

        if (input.Meyar.Length > 4000 || (input.Sual?.Length ?? 0) > 4000 || (input.Cavab?.Length ?? 0) > 6000)
        {
            throw new ValidationFailedException("meyar", "Sualın mətni, meyarı və ya həlli çox uzundur.");
        }

        var files = await ReadImagesAsync(images, allowEmpty: false, ct);

        return await _quota.RunAsync(
            AiFeature.OpenGrade,
            files.Count,
            () => _client.CompleteJsonAsync(KsqAiPrompts.Grade(input), files, 4_000, 120, ct),
            ct);
    }

    public async Task<string> ReadStandardsAsync(IReadOnlyList<KsqUpload> images, string? text, CancellationToken ct)
    {
        var cleanText = CleanText(text);
        var files = await ReadImagesAsync(images, allowEmpty: cleanText is not null, ct);

        var prompt = KsqAiPrompts.Standards(files.Count > 0, cleanText is not null);
        if (cleanText is not null)
        {
            prompt += "\n\n---\n" + cleanText;
        }

        return await _quota.RunAsync(
            AiFeature.Standards,
            files.Count,
            () => _client.CompleteJsonAsync(prompt, files, 3_000, 90, ct),
            ct);
    }

    public async Task<string> ReadClassResultsAsync(
        IReadOnlyList<KsqUpload> images, int closedCount, int openCount, CancellationToken ct)
    {
        if (closedCount is < 1 or > KsqScoring.MaxClosed)
        {
            throw new ValidationFailedException("closedCount", $"Qapalı sual sayı 1-{KsqScoring.MaxClosed} aralığında olmalıdır.");
        }

        if (openCount is < 0 or > KsqScoring.MaxOpen)
        {
            throw new ValidationFailedException("openCount", $"Açıq sual sayı 0-{KsqScoring.MaxOpen} aralığında olmalıdır.");
        }

        var files = await ReadImagesAsync(images, allowEmpty: false, ct);

        // 35-40 şagirdlik sinfin tam cədvəli uzun cavabdır.
        return await _quota.RunAsync(
            AiFeature.ClassResults,
            files.Count,
            () => _client.CompleteJsonAsync(
                KsqAiPrompts.ClassResults(files.Count, closedCount, openCount), files, 12_000, 150, ct),
            ct);
    }

    public async Task<ExamImportDto> ReadExamAsync(IReadOnlyList<KsqUpload> images, string? text, bool includeWritten, bool passages, CancellationToken ct)
    {
        var cleanText = CleanText(text);
        var files = await ReadImagesAsync(images, allowEmpty: cleanText is not null, ct, _maxExamImages);

        var prompt = ExamImport.BuildPrompt(files.Count, cleanText is not null);
        if (cleanText is not null)
        {
            prompt += "\n\n---\n" + cleanText;
        }

        return await _quota.RunAsync(
            AiFeature.ExamImport,
            files.Count,
            async () =>
            {
                // Sual tapılmasa xəta atılır — müəllimin aylıq limitindən getmir.
                var result = ExamImport.Parse(await _client.CompleteJsonAsync(prompt, files, 24_000, 180, ct), includeWritten, files.Count, passages);
                return result.Questions.Count > 0
                    ? result
                    : throw new ValidationFailedException(
                        "file", "Bu faylda sistemin yoxlaya biləcəyi sual tapılmadı. Bu cəhd limitinizdən çıxılmadı.");
            },
            ct);
    }

    public async Task<ExamImportDto> WriteTrainingExamAsync(
        TrainingDetailDto training, IReadOnlyList<KsqUpload> images, string? text, CancellationToken ct)
    {
        var cleanText = CleanText(text);
        var files = await ReadImagesAsync(images, allowEmpty: true, ct, _maxExamImages);
        var prompt = TrainingExamAi.BuildPrompt(training, files.Count > 0 || cleanText is not null);
        if (cleanText is not null)
        {
            prompt += "\n\n--- MATERIAL ---\n" + cleanText;
        }

        return await _quota.RunAsync(
            AiFeature.ExamImport,
            files.Count,
            async () =>
            {
                var result = TrainingExamAi.Finish(
                    ExamImport.Parse(await _client.CompleteJsonAsync(prompt, files, 12_000, 180, ct)));
                return result.Questions.Count > 0
                    ? result
                    : throw new ValidationFailedException("file", "AI sual qura bilmədi. Yenidən cəhd edin və ya material yükləyin.");
            },
            ct);
    }

    // ------------------------------------------------------------ köməkçilər

    private static void ValidateQuestion(int questionNo, decimal maxPoints)
    {
        if (questionNo is < 1 or > KsqScoring.MaxClosed + KsqScoring.MaxOpen)
        {
            throw new ValidationFailedException("questionNo", "Sualın nömrəsi düzgün deyil.");
        }

        if (maxPoints is < 0 or > 100)
        {
            throw new ValidationFailedException("maxPoints", "Sualın balı 0-100 aralığında olmalıdır.");
        }
    }

    private static string? CleanText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (text.Length > MaxTextLength)
        {
            throw new ValidationFailedException("text", "Faylın mətni çox uzundur.");
        }

        return text.Trim();
    }

    private async Task<List<KsqAiImage>> ReadImagesAsync(
        IReadOnlyList<KsqUpload> images, bool allowEmpty, CancellationToken ct, int? max = null)
    {
        var maxImages = max ?? _maxImages;
        var userId = _currentUser.RequireUserId();

        if (images.Count == 0 && !allowEmpty)
        {
            throw new ValidationFailedException("images", "Ən azı bir şəkil seçin.");
        }

        if (images.Count > maxImages)
        {
            throw new ValidationFailedException("images", $"Bir yoxlamaya ən çox {maxImages} şəkil göndərmək olar.");
        }

        foreach (var image in images)
        {
            var type = image.ContentType.Split(';')[0].Trim().ToLowerInvariant();
            if (!AllowedImageTypes.Contains(type))
            {
                throw new ValidationFailedException("images", "Yalnız JPEG, PNG və ya WEBP şəkil qəbul olunur.");
            }

            if (image.Length <= 0 || image.Length > _options.MaxImageBytes)
            {
                throw new ValidationFailedException(
                    "images", $"Şəklin ölçüsü {_options.MaxImageBytes / (1024 * 1024)} MB-dan çox ola bilməz.");
            }
        }

        // Limit yoxlanılandan sonra oxunur — limit dolubsa şəkillər yaddaşa yüklənmir.
        _rateLimiter.Acquire(userId);

        var result = new List<KsqAiImage>(images.Count);
        foreach (var image in images)
        {
            using var buffer = new MemoryStream((int)image.Length);
            await image.Content.CopyToAsync(buffer, ct);
            result.Add(new KsqAiImage(buffer.ToArray(), image.ContentType.Split(';')[0].Trim().ToLowerInvariant()));
        }

        return result;
    }
}
