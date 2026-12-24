using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Mappings;
using MimeduAz.Application.Common.Options;
using MimeduAz.Application.Common.Utilities;
using MimeduAz.Contracts.Ksq;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

public sealed class KsqService : IKsqService
{
    private static readonly string[] AllowedImageTypes = { "image/jpeg", "image/png", "image/webp" };

    private readonly IApplicationDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IKsqCardReader _reader;
    private readonly IKsqScanRateLimiter _rateLimiter;
    private readonly KsqOptions _options;

    public KsqService(
        IApplicationDbContext db,
        ICurrentUserService currentUser,
        IKsqCardReader reader,
        IKsqScanRateLimiter rateLimiter,
        IOptions<KsqOptions> options,
        IAiQuotaService quota)
    {
        _db = db;
        _currentUser = currentUser;
        _reader = reader;
        _rateLimiter = rateLimiter;
        _options = options.Value;
        _quota = quota;
    }

    private readonly IAiQuotaService _quota;

    // ------------------------------------------------------------ Testlər (açar)

    public async Task<IReadOnlyList<KsqTestDto>> GetTestsAsync(CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();

        var tests = await _db.KsqTests
            .AsNoTracking()
            .Where(t => t.UserId == userId)
            .OrderBy(t => t.CreatedAt)
            .ToListAsync(ct);

        return tests.Select(t => t.ToDto()).ToList();
    }

    public async Task<KsqTestDto> CreateTestAsync(SaveKsqTestRequest request, CancellationToken ct)
    {
        var test = new KsqTest { UserId = _currentUser.RequireUserId() };
        Apply(test, request);

        _db.KsqTests.Add(test);
        await _db.SaveChangesAsync(ct);

        return test.ToDto();
    }

    public async Task<KsqTestDto> UpdateTestAsync(Guid id, SaveKsqTestRequest request, CancellationToken ct)
    {
        var test = await FindOwnTestAsync(id, ct);
        Apply(test, request);
        test.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);

        return test.ToDto();
    }

    public async Task DeleteTestAsync(Guid id, CancellationToken ct)
    {
        var test = await FindOwnTestAsync(id, ct);

        // InMemory provayderi DB səviyyəsində cascade etmir - nəticələri açıq silirik.
        var results = await _db.KsqResults.Where(r => r.TestId == id).ToListAsync(ct);
        _db.KsqResults.RemoveRange(results);
        _db.KsqTests.Remove(test);

        await _db.SaveChangesAsync(ct);
    }

    private static void Apply(KsqTest test, SaveKsqTestRequest request)
    {
        var closed = request.ClosedPoints.Count;

        test.Name = request.Name.Trim();
        test.ClosedPoints = request.ClosedPoints.ToList();
        test.OpenPoints = request.OpenPoints.ToList();
        test.KeyA = KsqScoring.Normalize(request.KeyA.Select(KsqScoring.NormalizeLetter), closed, null);
        test.KeyB = KsqScoring.Normalize(request.KeyB.Select(KsqScoring.NormalizeLetter), closed, null);

        var open = request.OpenPoints.Count;

        // Göndərilməyən (null) sahə dəyişmir; sual sayı dəyişibsə mövcud siyahı ona uyğunlaşdırılır.
        test.ClosedStandards = KsqScoring.Normalize(
            (request.ClosedStandards ?? test.ClosedStandards.Cast<string?>().ToList()).Select(CleanStandard),
            closed, string.Empty);
        test.OpenStandards = KsqScoring.Normalize(
            (request.OpenStandards ?? test.OpenStandards.Cast<string?>().ToList()).Select(CleanStandard),
            open, string.Empty);
        test.OpenQuestions = KsqScoring.Normalize(
            request.OpenQuestions is null
                ? test.OpenQuestions
                : request.OpenQuestions.Select(q => new KsqOpenQuestion
                {
                    Sual = q?.Sual?.Trim() ?? string.Empty,
                    Meyar = q?.Meyar?.Trim() ?? string.Empty,
                    Cavab = q?.Cavab?.Trim() ?? string.Empty
                }),
            open, new KsqOpenQuestion());

        if (request.Fenn is not null)
        {
            test.Fenn = request.Fenn.Trim();
        }

        if (request.KsqNo is not null)
        {
            test.KsqNo = request.KsqNo.Trim();
        }
    }

    private static string CleanStandard(string? value) => value?.Trim() ?? string.Empty;

    private async Task<KsqTest> FindOwnTestAsync(Guid id, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();

        // Başqasının testi "tapılmadı" kimi qaytarılır - mövcudluğu da gizlədilir.
        return await _db.KsqTests.FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId, ct)
               ?? throw NotFoundException.For("Test", id);
    }

    // ------------------------------------------------------------ Nəticələr

    public async Task<KsqResultListDto> GetResultsAsync(Guid? testId, string? sinif, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();

        var scope = _db.KsqResults.AsNoTracking().Where(r => r.UserId == userId);
        if (testId is not null)
        {
            scope = scope.Where(r => r.TestId == testId);
        }

        // Sinif seçimi testə görə daralır, amma seçilmiş sinifdən asılı olmur.
        var classes = await scope
            .Where(r => r.Sinif != string.Empty)
            .Select(r => r.Sinif)
            .Distinct()
            .ToListAsync(ct);

        var items = scope;
        if (!string.IsNullOrWhiteSpace(sinif))
        {
            var value = sinif.Trim();
            items = items.Where(r => r.Sinif == value);
        }

        var results = await items.OrderByDescending(r => r.CreatedAt).ToListAsync(ct);

        return new KsqResultListDto(
            results.Select(r => r.ToDto()).ToList(),
            classes.OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList());
    }

    public async Task<KsqResultDto> SaveResultAsync(SaveKsqResultRequest request, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var test = await FindOwnTestAsync(request.TestId, ct);

        var result = Build(userId, test, request);
        _db.KsqResults.Add(result);
        await _db.SaveChangesAsync(ct);

        return result.ToDto();
    }

    public async Task<IReadOnlyList<KsqResultDto>> SaveResultsAsync(
        SaveKsqResultsBulkRequest request, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();

        var testIds = request.Items.Select(i => i.TestId).Distinct().ToList();
        var tests = await _db.KsqTests
            .Where(t => t.UserId == userId && testIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, ct);

        var missing = testIds.FirstOrDefault(id => !tests.ContainsKey(id));
        if (missing != Guid.Empty)
        {
            throw NotFoundException.For("Test", missing);
        }

        // Əvvəl hamısı yoxlanılır - biri səhvdirsə heç biri saxlanmır.
        var results = request.Items.Select(item => Build(userId, tests[item.TestId], item)).ToList();

        _db.KsqResults.AddRange(results);
        await _db.SaveChangesAsync(ct);

        return results.Select(r => r.ToDto()).ToList();
    }

    public async Task DeleteResultAsync(Guid id, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();

        var result = await _db.KsqResults.FirstOrDefaultAsync(r => r.Id == id && r.UserId == userId, ct)
                     ?? throw NotFoundException.For("Nəticə", id);

        _db.KsqResults.Remove(result);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<AssignKsqClassResultDto> AssignClassAsync(AssignKsqClassRequest request, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        await FindOwnTestAsync(request.TestId, ct);

        var sinif = request.Sinif.Trim();
        var results = await _db.KsqResults
            .Where(r => r.UserId == userId && r.TestId == request.TestId && r.Sinif == string.Empty)
            .ToListAsync(ct);

        foreach (var result in results)
        {
            result.Sinif = sinif;
        }

        await _db.SaveChangesAsync(ct);
        return new AssignKsqClassResultDto(results.Count);
    }

    // ------------------------------------------------------------ Təhlil üçün profil

    public async Task<KsqProfileDto> GetProfileAsync(CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var profile = await _db.KsqProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == userId, ct);
        return profile.ToDto();
    }

    public async Task<KsqProfileDto> SaveProfileAsync(SaveKsqProfileRequest request, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var profile = await _db.KsqProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct);

        if (profile is null)
        {
            profile = new KsqProfile { UserId = userId };
            _db.KsqProfiles.Add(profile);
        }

        profile.School = request.School?.Trim() ?? string.Empty;
        profile.Teacher = request.Teacher?.Trim() ?? string.Empty;
        profile.ClassSizes = request.ClassSizes
            .Where(c => !string.IsNullOrWhiteSpace(c.Sinif) && c.Count > 0)
            .GroupBy(c => c.Sinif.Trim())
            .Select(g => new KsqClassSize { Sinif = g.Key, Count = g.Last().Count })
            .ToList();
        profile.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        return profile.ToDto();
    }

    /// <summary>
    /// Balı client-dən götürmür - açara görə (hazır nəticədə səhv sualların nömrələrinə görə) yenidən hesablayır.
    /// </summary>
    private static KsqResult Build(Guid userId, KsqTest test, SaveKsqResultRequest request)
    {
        var variant = request.Variant.Trim().ToUpperInvariant();
        var key = variant == "B" ? test.KeyB : test.KeyA;

        var closed = test.ClosedPoints.Count;
        var manual = request.Sehv is not null;

        if (manual)
        {
            if (request.Sehv!.Any(n => n < 1 || n > closed))
            {
                throw new BadRequestException($"Səhv sualın nömrəsi 1-{closed} aralığında olmalıdır.");
            }
        }
        else if (!KsqScoring.KeyReady(key, closed))
        {
            throw new BadRequestException($"\"{test.Name}\" testinin {variant} variantının açarı hazır deyil.");
        }
        else if (request.Cavablar.Count == 0)
        {
            // Hazır nəticəni bu formatı bilməyən köhnə tətbiq yenidən saxlasa, hamısı səhv sayılardı.
            throw new BadRequestException(
                "Bu nəticə əllə daxil edilib. Onu dəyişmək üçün mimedu.az saytından istifadə edin.");
        }

        var answers = manual
            ? new List<string?>()
            : KsqScoring.Normalize(request.Cavablar.Select(KsqScoring.NormalizeLetter), closed, null);

        var openScores = KsqScoring.Normalize<decimal?>(request.Aciq, test.OpenPoints.Count, null)
            .Select((value, j) => Math.Clamp(value ?? 0, 0, test.OpenPoints[j]))
            .ToList();

        var score = manual
            ? KsqScoring.ComputeFromWrong(test.ClosedPoints, test.OpenPoints, request.Sehv!, openScores)
            : KsqScoring.Compute(
                test.ClosedPoints, test.OpenPoints, key, answers, openScores.Select(v => (decimal?)v).ToList());

        return new KsqResult
        {
            UserId = userId,
            TestId = test.Id,
            TestName = test.Name,
            Sinif = request.Sinif?.Trim() ?? string.Empty,
            Ad = request.Ad?.Trim() ?? string.Empty,
            Variant = variant,
            Kod = request.Kod?.Trim() ?? string.Empty,
            Answers = answers,
            OpenScores = openScores,
            Score = score.Bal,
            MaxScore = score.Max,
            WrongQuestions = score.Sehv.ToList()
        };
    }

    // ------------------------------------------------------------ Şəkil oxuma

    public async Task<KsqScanResultDto> ScanAsync(
        Stream image, string contentType, long length, int closedCount, int openCount, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();

        if (closedCount is < 1 or > KsqScoring.MaxClosed)
        {
            throw new ValidationFailedException("closedCount", $"Qapalı sual sayı 1-{KsqScoring.MaxClosed} aralığında olmalıdır.");
        }

        if (openCount is < 0 or > KsqScoring.MaxOpen)
        {
            throw new ValidationFailedException("openCount", $"Açıq sual sayı 0-{KsqScoring.MaxOpen} aralığında olmalıdır.");
        }

        var type = contentType.Split(';')[0].Trim().ToLowerInvariant();
        if (!AllowedImageTypes.Contains(type))
        {
            throw new ValidationFailedException("image", "Yalnız JPEG, PNG və ya WEBP şəkil qəbul olunur.");
        }

        if (length <= 0 || length > _options.MaxImageBytes)
        {
            throw new ValidationFailedException(
                "image", $"Şəklin ölçüsü {_options.MaxImageBytes / (1024 * 1024)} MB-dan çox ola bilməz.");
        }

        _rateLimiter.Acquire(userId);

        // Şəkil yalnız bu metodun ömrü boyu yaddaşda qalır.
        using var buffer = new MemoryStream((int)length);
        await image.CopyToAsync(buffer, ct);

        // Aylıq kart limiti sorğudan ƏVVƏL yoxlanır; uğurlu oxuma sayılır.
        var bytes = buffer.ToArray();
        return await _quota.RunAsync(
            AiFeature.Card, 1, () => _reader.ReadAsync(bytes, type, closedCount, openCount, ct), ct);
    }
}
