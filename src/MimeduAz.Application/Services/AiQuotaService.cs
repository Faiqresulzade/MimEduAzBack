using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Options;
using MimeduAz.Contracts.Ai;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

/// <summary>429 — AI limiti bitib (müəllimin və ya saytın gündəlik limiti). Sorğu AI-a göndərilmir.</summary>
public sealed class AiQuotaExceededException : AppException
{
    public AiQuotaExceededException(string message) : base(message, StatusCodes.TooManyRequests) { }
}

public interface IAiQuotaService
{
    /// <summary>
    /// AI çağırışını limit nəzarəti ilə icra edir: əvvəl limit yoxlanır (bitibsə sorğu göndərilmir),
    /// uğurlu çağırış müəllimin sayğacına yazılır, uğursuz göndərilmiş sorğu yalnız xərc qeydinə düşür.
    /// </summary>
    Task<T> RunAsync<T>(AiFeature feature, int images, Func<Task<T>> call, CancellationToken ct);

    Task<AiQuotaDto> GetMyQuotaAsync(CancellationToken ct);

    Task<AiUsageSummaryDto> GetSummaryAsync(CancellationToken ct);

    Task<AiQuotaDto> GrantAsync(GrantAiQuotaRequest request, CancellationToken ct);

    /// <summary>Ümumi limitləri və aylıq xərc həddini dəyişir (dərhal işləyir).</summary>
    Task<AiUsageSummaryDto> UpdateLimitsAsync(UpdateAiLimitsRequest request, CancellationToken ct);
}

public sealed class AiQuotaService : IAiQuotaService
{
    /// <summary>Müəllimə göstərilən funksiyalar (sıra ilə).</summary>
    private static readonly AiFeature[] TeacherFeatures =
    {
        AiFeature.Card, AiFeature.OpenGrade, AiFeature.Solve,
        AiFeature.KeyExtract, AiFeature.Criteria, AiFeature.Standards,
        AiFeature.ExamImport, AiFeature.ClassResults
    };

    private readonly IApplicationDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IAiUsageTracker _tracker;
    private readonly AiLimitsOptions _configured;
    private readonly INotificationService? _notifications;

    /// <summary>Konfiqurasiya + paneldən dəyişdirilmiş dəyərlər (<see cref="LoadLimitsAsync"/>).</summary>
    private AiLimitsOptions _limits;
    private readonly OpenRouterOptions _openRouter;
    private readonly TimeProvider _time;
    private readonly ILogger<AiQuotaService> _logger;

    public AiQuotaService(
        IApplicationDbContext db,
        ICurrentUserService currentUser,
        IAiUsageTracker tracker,
        IOptions<AiLimitsOptions> limits,
        IOptions<OpenRouterOptions> openRouter,
        TimeProvider time,
        ILogger<AiQuotaService> logger,
        INotificationService? notifications = null)
    {
        _db = db;
        _currentUser = currentUser;
        _tracker = tracker;
        _configured = limits.Value;
        _limits = _configured;
        _notifications = notifications;
        _openRouter = openRouter.Value;
        _time = time;
        _logger = logger;
    }

    // ------------------------------------------------------------ adlar və limitlər

    public static string Key(AiFeature feature) => feature switch
    {
        AiFeature.Card => "card",
        AiFeature.OpenGrade => "openGrade",
        AiFeature.Solve => "solve",
        AiFeature.KeyExtract => "keyExtract",
        AiFeature.Criteria => "criteria",
        AiFeature.Standards => "standards",
        AiFeature.Syllabus => "syllabus",
        AiFeature.ExamImport => "examImport",
        AiFeature.ClassResults => "classResults",
        _ => feature.ToString()
    };

    public static string Label(AiFeature feature) => feature switch
    {
        AiFeature.Card => "Kart oxuma",
        AiFeature.OpenGrade => "Açıq sual yoxlaması",
        AiFeature.Solve => "Sual vərəqindən açar",
        AiFeature.KeyExtract => "Açarı fayldan oxuma",
        AiFeature.Criteria => "Meyarı şəkildən oxuma",
        AiFeature.Standards => "Standartları oxuma",
        AiFeature.Syllabus => "Təlim proqramı (admin)",
        AiFeature.ExamImport => "Sınağı fayldan oxuma",
        AiFeature.ClassResults => "Sinif siyahısını oxuma",
        _ => feature.ToString()
    };

    /// <summary>Baza limit və dövr: aylıq (true), ümumi (false); null — limitsiz.</summary>
    private (int Limit, bool Monthly)? BaseLimit(AiFeature feature) => feature switch
    {
        AiFeature.Card => (_limits.CardsPerMonth, true),
        AiFeature.OpenGrade => (_limits.OpenGradeTotal, false),
        AiFeature.Solve => (_limits.SolveTotal, false),
        AiFeature.KeyExtract => (_limits.KeyExtractPerMonth, true),
        AiFeature.Criteria => (_limits.CriteriaPerMonth, true),
        AiFeature.Standards => (_limits.StandardsPerMonth, true),
        AiFeature.ExamImport => (_limits.ExamImportPerMonth, true),
        AiFeature.ClassResults => (_limits.ClassResultsPerMonth, true),
        _ => null
    };

    private string ExhaustedMessage(AiFeature feature) => feature switch
    {
        AiFeature.Card =>
            "Bu ayın kart limiti bitdi, gələn ayın 1-də yenilənəcək. Cavabları əllə qeyd edə bilərsiniz.",
        AiFeature.OpenGrade =>
            "Pulsuz yoxlamalarınız bitdi. Balı əllə yaza bilərsiniz. Daha çox yoxlama üçün bizimlə əlaqə saxlayın.",
        AiFeature.Solve =>
            "Sual vərəqindən açar çıxarmaq üçün pulsuz limitiniz bitdi. Açarı əllə qeyd edə bilərsiniz. " +
            "Daha çox üçün bizimlə əlaqə saxlayın.",
        AiFeature.ExamImport =>
            "Bu ay AI ilə sınaq oxutmaq limitiniz bitdi, gələn ayın 1-də yenilənəcək. Sualları əllə yaza bilərsiniz.",
        _ =>
            $"Bu ay üçün \"{Label(feature)}\" limiti bitdi, gələn ayın 1-də yenilənəcək. Məlumatı əllə daxil edə bilərsiniz."
    };

    private const string GlobalPausedMessage =
        "Bu gün AI funksiyaları müvəqqəti dayandırılıb, sabah bərpa olunacaq. Cavabları və balları əllə qeyd edə bilərsiniz.";

    private const string BudgetPausedMessage =
        "AI funksiyaları bu ay üçün dayandırılıb, gələn ayın 1-də bərpa olunacaq. Cavabları və balları əllə qeyd edə bilərsiniz.";

    private async Task LoadLimitsAsync(CancellationToken ct) =>
        _limits = _configured.With(await _db.AiSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == AiSettings.SingletonId, ct));

    private async Task<decimal> SpentThisMonthAsync(CancellationToken ct)
    {
        var monthStart = MonthStartUtc;
        return await _db.AiUsageLogs
            .Where(l => l.CreatedAt >= monthStart)
            .SumAsync(l => (decimal?)l.CostUsd, ct) ?? 0m;
    }

    // ------------------------------------------------------------ vaxt sərhədləri (Bakı vaxtı)

    private TimeSpan Offset => TimeSpan.FromHours(_limits.TimeZoneOffsetHours);
    private DateTime NowUtc => _time.GetUtcNow().UtcDateTime;
    private DateTime LocalNow => NowUtc + Offset;
    private DateTime DayStartUtc => DateTime.SpecifyKind(LocalNow.Date - Offset, DateTimeKind.Utc);

    private DateTime MonthStartUtc =>
        DateTime.SpecifyKind(new DateTime(LocalNow.Year, LocalNow.Month, 1) - Offset, DateTimeKind.Utc);

    private DateTime NextMonthStartUtc =>
        DateTime.SpecifyKind(new DateTime(LocalNow.Year, LocalNow.Month, 1).AddMonths(1) - Offset, DateTimeKind.Utc);

    private DateTime WeekStartUtc
    {
        get
        {
            var local = LocalNow.Date;
            var daysSinceMonday = ((int)local.DayOfWeek + 6) % 7;
            return DateTime.SpecifyKind(local.AddDays(-daysSinceMonday) - Offset, DateTimeKind.Utc);
        }
    }

    // ------------------------------------------------------------ limit nəzarəti

    public async Task<T> RunAsync<T>(AiFeature feature, int images, Func<Task<T>> call, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        await EnsureAllowedAsync(userId, feature, ct);

        _tracker.Reset();
        try
        {
            var result = await call();
            await LogAsync(userId, feature, images, success: true, CancellationToken.None);
            return result;
        }
        catch
        {
            // Sorğu göndərilibsə xərc yarana bilər — qeydə düşür, amma müəllimin limitindən getmir.
            if (_tracker.Sent)
            {
                await LogAsync(userId, feature, images, success: false, CancellationToken.None);
            }

            throw;
        }
    }

    private async Task EnsureAllowedAsync(Guid userId, AiFeature feature, CancellationToken ct)
    {
        await LoadLimitsAsync(ct);

        if (await SpentThisMonthAsync(ct) >= _limits.MonthlyBudgetUsd)
        {
            _logger.LogWarning("AI aylıq xərc həddi dolub — sorğu göndərilmədi ({Feature}).", Key(feature));
            throw new AiQuotaExceededException(BudgetPausedMessage);
        }

        var dayStart = DayStartUtc;
        var today = await _db.AiUsageLogs.CountAsync(l => l.CreatedAt >= dayStart, ct);
        if (today >= _limits.GlobalDailyRequests)
        {
            _logger.LogWarning(
                "AI gündəlik ümumi limiti ({Limit}) dolub — sorğu göndərilmədi ({Feature}).",
                _limits.GlobalDailyRequests, Key(feature));
            throw new AiQuotaExceededException(GlobalPausedMessage);
        }

        if (_currentUser.IsAdmin)
        {
            return;
        }

        var quota = (await ComputeAllAsync(userId, ct)).FirstOrDefault(q => q.Feature == Key(feature));
        if (quota is not null && quota.Remaining <= 0)
        {
            throw new AiQuotaExceededException(ExhaustedMessage(feature));
        }
    }

    /// <summary>
    /// Verilən müəllimlərin limitləri — say nə qədər olsa da bazaya cəmi iki sorğu gedir
    /// (hər müəllim və funksiya üçün ayrıca sorğu admin səhifəsini dəqiqələrlə gözlədirdi).
    /// </summary>
    private async Task<Dictionary<Guid, IReadOnlyList<AiFeatureQuotaDto>>> ComputeAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        var monthStart = MonthStartUtc;

        var used = await _db.AiUsageLogs.AsNoTracking()
            .Where(l => l.UserId != null && userIds.Contains(l.UserId.Value) && l.Success)
            .GroupBy(l => new { l.UserId, l.Feature })
            .Select(g => new
            {
                UserId = g.Key.UserId!.Value,
                g.Key.Feature,
                Total = g.Count(),
                Month = g.Sum(l => l.CreatedAt >= monthStart ? 1 : 0)
            })
            .ToListAsync(ct);
        var usedBy = used.ToDictionary(u => (u.UserId, u.Feature));

        var grants = await _db.AiQuotaGrants.AsNoTracking()
            .Where(g => userIds.Contains(g.UserId))
            .Select(g => new { g.UserId, g.Feature, g.PeriodStart, g.Amount })
            .ToListAsync(ct);
        var grantsBy = grants.ToLookup(g => (g.UserId, g.Feature));

        return userIds.Distinct().ToDictionary(id => id, id =>
        {
            var list = new List<AiFeatureQuotaDto>();
            foreach (var feature in TeacherFeatures)
            {
                if (BaseLimit(feature) is not var (limit, monthly))
                {
                    continue;
                }

                usedBy.TryGetValue((id, feature), out var usage);
                var count = (monthly ? usage?.Month : usage?.Total) ?? 0;
                var total = limit + grantsBy[(id, feature)]
                    .Where(g => monthly ? g.PeriodStart == monthStart : g.PeriodStart == null)
                    .Sum(g => g.Amount);
                list.Add(new AiFeatureQuotaDto(
                    Key(feature), Label(feature), monthly ? "month" : "total",
                    total, count, Math.Max(0, total - count), monthly ? NextMonthStartUtc : null));
            }

            return (IReadOnlyList<AiFeatureQuotaDto>)list;
        });
    }

    private async Task<IReadOnlyList<AiFeatureQuotaDto>> ComputeAllAsync(Guid userId, CancellationToken ct) =>
        (await ComputeAsync(new[] { userId }, ct))[userId];

    private async Task LogAsync(Guid userId, AiFeature feature, int images, bool success, CancellationToken ct)
    {
        var usage = _tracker.Usage;
        var prompt = usage?.PromptTokens ?? 0;
        var completion = usage?.CompletionTokens ?? 0;
        var estimated = usage?.CostUsd is null;
        var cost = usage?.CostUsd
                   ?? (prompt * _limits.InputPricePerMillionTokens + completion * _limits.OutputPricePerMillionTokens)
                   / 1_000_000m;

        _db.AiUsageLogs.Add(new AiUsageLog
        {
            UserId = userId,
            Feature = feature,
            CreatedAt = NowUtc,
            Success = success,
            Model = usage?.Model ?? _openRouter.VisionModel,
            PromptTokens = prompt,
            CompletionTokens = completion,
            CostUsd = Math.Round(cost, 6),
            CostEstimated = estimated,
            Images = images
        });

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            // Qeyd yazılmasa da müəllimin nəticəsi itməsin.
            _logger.LogError(ex, "AI istifadə qeydi yazılmadı ({Feature}).", Key(feature));
            return;
        }

        try
        {
            await NotifyBudgetAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "AI xərc bildirişi göndərilmədi.");
        }
    }

    /// <summary>Aylıq həddin 80%-i və 100%-i keçiləndə adminə ayda bir dəfə bildiriş yazır.</summary>
    private async Task NotifyBudgetAsync(CancellationToken ct)
    {
        var budget = _limits.MonthlyBudgetUsd;
        var spent = await SpentThisMonthAsync(ct);
        if (_notifications is null || spent < budget * 0.8m)
        {
            return;
        }

        var month = MonthStartUtc;
        var amounts = FormattableString.Invariant($"Bu ay ${spent:0.00} xərclənib, hədd ${budget:0.00}.");

        var full = spent >= budget;
        var settings = await _db.AiSettings.FirstOrDefaultAsync(s => s.Id == AiSettings.SingletonId, ct);
        if (settings is null || (full ? settings.BudgetStoppedMonth : settings.BudgetWarnedMonth) == month)
        {
            return;
        }

        settings.BudgetWarnedMonth = month;
        if (full)
        {
            settings.BudgetStoppedMonth = month;
        }

        try
        {
            // Sütunlar concurrency token-dir: eyni anda bitən iki sorğudan yalnız biri bildiriş göndərir.
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            foreach (var entry in ex.Entries)
            {
                entry.State = EntityState.Detached;
            }

            return;
        }

        if (full)
        {
            await _notifications.NotifyAdminsAsync(
                "AI dayandırıldı: aylıq xərc həddi doldu",
                $"{amounts} AI gələn ayın 1-nə qədər hamı üçün dayanıb. Davam etməsi üçün həddi artırın.",
                "/admin/ai-xerci", ct);
        }
        else
        {
            await _notifications.NotifyAdminsAsync(
                "AI xərci həddin 80%-nə çatdı",
                $"{amounts} Hədd dolanda AI ayın sonuna qədər özü dayanacaq.",
                "/admin/ai-xerci", ct);
        }
    }

    // ------------------------------------------------------------ müəllim üçün

    public async Task<AiQuotaDto> GetMyQuotaAsync(CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        await LoadLimitsAsync(ct);
        var budgetPaused = await SpentThisMonthAsync(ct) >= _limits.MonthlyBudgetUsd;
        var dayStart = DayStartUtc;
        var today = await _db.AiUsageLogs.CountAsync(l => l.CreatedAt >= dayStart, ct);

        return new AiQuotaDto(
            await ComputeAllAsync(userId, ct),
            budgetPaused || today >= _limits.GlobalDailyRequests,
            _currentUser.IsAdmin,
            budgetPaused);
    }

    // ------------------------------------------------------------ admin

    public async Task<AiUsageSummaryDto> GetSummaryAsync(CancellationToken ct)
    {
        await LoadLimitsAsync(ct);
        var dayStart = DayStartUtc;
        var weekStart = WeekStartUtc;
        var monthStart = MonthStartUtc;

        // Bir sorğu: həftə əvvəlki ayda başlaya bilər.
        var periodStart = weekStart < monthStart ? weekStart : monthStart;
        var periodRows = await _db.AiUsageLogs.AsNoTracking()
            .Where(l => l.CreatedAt >= periodStart)
            .Select(l => new { l.CreatedAt, l.Feature, l.Success, l.PromptTokens, l.CompletionTokens, l.CostUsd })
            .ToListAsync(ct);

        AiPeriodTotalsDto Totals(string period, DateTime from)
        {
            var rows = periodRows.Where(l => l.CreatedAt >= from).ToList();
            return new AiPeriodTotalsDto(
                period,
                rows.Count,
                rows.Count(r => !r.Success),
                rows.Sum(r => r.PromptTokens),
                rows.Sum(r => r.CompletionTokens),
                rows.Sum(r => r.CostUsd));
        }

        var totals = new List<AiPeriodTotalsDto>
        {
            Totals("today", dayStart),
            Totals("week", weekStart),
            Totals("month", monthStart)
        };

        var monthRows = periodRows.Where(l => l.CreatedAt >= monthStart).ToList();
        var features = monthRows
            .GroupBy(r => r.Feature)
            .OrderBy(g => g.Key)
            .Select(g => new AiFeatureTotalsDto(Key(g.Key), Label(g.Key), g.Count(), g.Sum(r => r.CostUsd)))
            .ToList();

        // Qeydlər azdır (gündəlik ümumi limit var) — qruplaşdırma yaddaşda aparılır.
        var userRows = await _db.AiUsageLogs.AsNoTracking()
            .Where(l => l.UserId != null)
            .Select(l => new { UserId = l.UserId!.Value, l.CreatedAt, l.CostUsd })
            .ToListAsync(ct);
        var perUser = userRows
            .GroupBy(l => l.UserId)
            .Select(g => new
            {
                UserId = g.Key,
                RequestsThisMonth = g.Count(l => l.CreatedAt >= monthStart),
                CostThisMonth = g.Where(l => l.CreatedAt >= monthStart).Sum(l => l.CostUsd),
                CostTotal = g.Sum(l => l.CostUsd),
                LastUsedAt = (DateTime?)g.Max(l => l.CreatedAt)
            })
            .ToList();

        var granted = await _db.AiQuotaGrants.AsNoTracking().Select(g => g.UserId).Distinct().ToListAsync(ct);
        var userIds = perUser.Select(u => u.UserId).Union(granted).ToList();
        var users = await _db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.Email })
            .ToDictionaryAsync(u => u.Id, ct);

        var quotas = await ComputeAsync(userIds, ct);
        var teachers = new List<AiTeacherUsageDto>();
        foreach (var id in userIds)
        {
            var stats = perUser.FirstOrDefault(u => u.UserId == id);
            users.TryGetValue(id, out var user);
            teachers.Add(new AiTeacherUsageDto(
                id,
                user?.FullName ?? "(silinmiş istifadəçi)",
                user?.Email ?? string.Empty,
                stats?.RequestsThisMonth ?? 0,
                stats?.CostThisMonth ?? 0,
                stats?.CostTotal ?? 0,
                stats?.LastUsedAt,
                quotas[id]));
        }

        var todayCount = totals[0].Requests;
        DateTime? pausedAt = null;
        if (todayCount >= _limits.GlobalDailyRequests && _limits.GlobalDailyRequests > 0)
        {
            pausedAt = await _db.AiUsageLogs.AsNoTracking()
                .Where(l => l.CreatedAt >= dayStart)
                .OrderBy(l => l.CreatedAt)
                .Skip(_limits.GlobalDailyRequests - 1)
                .Select(l => (DateTime?)l.CreatedAt)
                .FirstOrDefaultAsync(ct);
        }

        var recentRows = await _db.AiUsageLogs.AsNoTracking()
            .OrderByDescending(l => l.CreatedAt)
            .Take(40)
            .Select(l => new
            {
                l.CreatedAt, l.UserId, l.Feature, l.Success, l.Model, l.PromptTokens,
                l.CompletionTokens, l.CostUsd, l.CostEstimated, l.Images
            })
            .ToListAsync(ct);
        var recentUserIds = recentRows.Where(r => r.UserId != null).Select(r => r.UserId!.Value).Distinct().ToList();
        var recentUsers = await _db.Users.AsNoTracking()
            .Where(u => recentUserIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.Email })
            .ToDictionaryAsync(u => u.Id, ct);

        var recent = recentRows.Select(r =>
        {
            var user = r.UserId is { } uid && recentUsers.TryGetValue(uid, out var found) ? found : null;
            return new AiUsageLogDto(
                r.CreatedAt, user?.FullName, user?.Email, Key(r.Feature), Label(r.Feature), r.Success, r.Model,
                r.PromptTokens, r.CompletionTokens, r.CostUsd, r.CostEstimated, r.Images);
        }).ToList();

        return new AiUsageSummaryDto(
            _openRouter.VisionModel,
            new AiLimitSettingsDto(
                _limits.CardsPerMonth, _limits.OpenGradeTotal, _limits.SolveTotal, _limits.KeyExtractPerMonth,
                _limits.CriteriaPerMonth, _limits.StandardsPerMonth, _limits.GlobalDailyRequests,
                _limits.MaxImagesPerRequest, _limits.MonthlyBudgetUsd, _limits.ExamImportPerMonth),
            todayCount,
            todayCount >= _limits.GlobalDailyRequests,
            pausedAt,
            totals,
            features,
            teachers.OrderByDescending(t => t.CostThisMonthUsd).ThenBy(t => t.FullName).ToList(),
            recent,
            totals[2].CostUsd >= _limits.MonthlyBudgetUsd);
    }

    public async Task<AiUsageSummaryDto> UpdateLimitsAsync(UpdateAiLimitsRequest request, CancellationToken ct)
    {
        var perTeacher = new[]
        {
            request.CardsPerMonth, request.OpenGradeTotal, request.SolveTotal,
            request.KeyExtractPerMonth, request.CriteriaPerMonth, request.StandardsPerMonth,
            request.ExamImportPerMonth ?? 0
        };
        if (perTeacher.Any(v => v is < 0 or > 10_000))
        {
            throw new ValidationFailedException("limits", "Müəllim limitləri 0-10000 aralığında olmalıdır.");
        }

        if (request.GlobalDailyRequests is < 1 or > 10_000)
        {
            throw new ValidationFailedException("globalDailyRequests", "Gündəlik ümumi limit 1-10000 aralığında olmalıdır.");
        }

        if (request.MonthlyBudgetUsd is < 1m or > 1_000m)
        {
            throw new ValidationFailedException("monthlyBudgetUsd", "Aylıq xərc həddi 1-1000 dollar aralığında olmalıdır.");
        }

        var settings = await _db.AiSettings.FirstOrDefaultAsync(s => s.Id == AiSettings.SingletonId, ct);
        if (settings is null)
        {
            settings = new AiSettings();
            _db.AiSettings.Add(settings);
        }

        settings.CardsPerMonth = request.CardsPerMonth;
        settings.OpenGradeTotal = request.OpenGradeTotal;
        settings.SolveTotal = request.SolveTotal;
        settings.KeyExtractPerMonth = request.KeyExtractPerMonth;
        settings.CriteriaPerMonth = request.CriteriaPerMonth;
        settings.StandardsPerMonth = request.StandardsPerMonth;
        settings.ExamImportPerMonth = request.ExamImportPerMonth ?? settings.ExamImportPerMonth;
        settings.GlobalDailyRequests = request.GlobalDailyRequests;
        settings.MonthlyBudgetUsd = Math.Round(request.MonthlyBudgetUsd, 2);
        settings.UpdatedAt = NowUtc;

        // Hədd artırılıbsa yeni həddə görə bildirişlər yenidən göndərilə bilsin.
        var spent = await SpentThisMonthAsync(ct);
        if (spent < settings.MonthlyBudgetUsd * 0.8m)
        {
            settings.BudgetWarnedMonth = null;
        }

        if (spent < settings.MonthlyBudgetUsd)
        {
            settings.BudgetStoppedMonth = null;
        }

        await _db.SaveChangesAsync(ct);
        return await GetSummaryAsync(ct);
    }

    public async Task<AiQuotaDto> GrantAsync(GrantAiQuotaRequest request, CancellationToken ct)
    {
        await LoadLimitsAsync(ct);
        var email = request.Email.Trim();
        var normalized = email.ToUpperInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == normalized || u.Email == email, ct)
                   ?? throw new NotFoundException("Bu e-poçtla müəllim tapılmadı.");

        var feature = TeacherFeatures.FirstOrDefault(f => string.Equals(Key(f), request.Feature, StringComparison.OrdinalIgnoreCase));
        if (feature == default)
        {
            throw new ValidationFailedException("feature", "Funksiya düzgün seçilməyib.");
        }

        if (request.Amount is < 1 or > 10_000)
        {
            throw new ValidationFailedException("amount", "Əlavə say 1-10000 aralığında olmalıdır.");
        }

        var monthly = BaseLimit(feature)!.Value.Monthly;
        _db.AiQuotaGrants.Add(new AiQuotaGrant
        {
            UserId = user.Id,
            Feature = feature,
            Amount = request.Amount,
            PeriodStart = monthly ? MonthStartUtc : null,
            Note = request.Note?.Trim() ?? string.Empty,
            GrantedBy = _currentUser.UserId,
            CreatedAt = NowUtc
        });
        await _db.SaveChangesAsync(ct);

        return new AiQuotaDto(await ComputeAllAsync(user.Id, ct), false, false);
    }
}
