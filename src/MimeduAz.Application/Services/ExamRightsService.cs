using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Contracts.Exams;
using MimeduAz.Domain.Constants;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

/// <summary>Sınaqların satış icazəsi, köçürmə yoxlaması və şikayətlər.</summary>
public interface IExamRightsService
{
    Task<ExamSalePermissionDto> GetMyPermissionAsync(CancellationToken ct);
    Task<ExamSalePermissionDto> RequestPermissionAsync(CancellationToken ct);
    Task<ExamSalePermissionDto> SetPermissionAsync(Guid userId, bool allowed, CancellationToken ct);

    /// <summary>Moderasiya üçün: oxşar sınaqlar, şikayətlərin sayı və müəllifin satış icazəsi.</summary>
    Task<ExamOriginDto> GetOriginAsync(Guid examId, CancellationToken ct);

    Task ReportAsync(Guid examId, ReportExamRequest request, CancellationToken ct);
    Task<IReadOnlyList<ExamReportDto>> GetOpenReportsAsync(CancellationToken ct);

    /// <summary>Şikayəti bağlayır. <paramref name="hide"/> — sınaq da kataloqdan çıxarılır.</summary>
    Task ResolveReportAsync(Guid reportId, bool hide, CancellationToken ct);
}

public static class ExamSaleRules
{
    public const string DimIsFree = "Blok və buraxılış sınaqları saytda pulsuzdur. Qiyməti silin.";

    /// <summary>Müəllim sınaq satmaq üçün həm diplom təsdiqindən keçməli, həm admindən icazə almalıdır.</summary>
    public static async Task EnsureCanSellExamsAsync(
        this IApplicationDbContext db, ICurrentUserService currentUser, CancellationToken ct)
    {
        await db.EnsureCanSellAsync(currentUser, ct);
        if (!currentUser.IsAdmin && !await db.HasExamSalesAsync(currentUser.RequireUserId(), ct))
        {
            throw new ForbiddenException(
                "Sınaq satmaq üçün administratorun icazəsi lazımdır. İndi sınağı pulsuz paylaşa bilərsiniz.");
        }
    }

    /// <summary>Diplom təsdiqi ayrıca yoxlanılır. Admin üçün icazə lazım deyil.</summary>
    public static async Task<bool> HasExamSalesAsync(this IApplicationDbContext db, Guid authorId, CancellationToken ct) =>
        await db.Users.AnyAsync(u => u.Id == authorId && u.ExamSalesAllowedAt != null, ct)
        || await db.UserRoles.AnyAsync(
            ur => ur.UserId == authorId && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == AppRoles.Admin), ct);

    /// <summary>Səbətə atanda və ödənişdən əvvəl: gizlədilmiş və ya icazəsi geri alınmış sınaq satılmır.</summary>
    public static async Task EnsureExamOnSaleAsync(this IApplicationDbContext db, Exam exam, CancellationToken ct)
    {
        if (exam.Status != ExamStatus.Approved || !exam.IsPaid
            || await db.ExamSections.AnyAsync(s => s.ExamId == exam.Id && s.DimMax != null, ct)
            || !await db.HasExamSalesAsync(exam.AuthorId, ct))
        {
            throw new BadRequestException($"«{exam.Name}» sınağı hazırda satışda deyil.");
        }
    }
}

public sealed class ExamRightsService : IExamRightsService
{
    private const int MaxText = 1000;
    private const int MaxOpenReportsPerUser = 10;

    private readonly IApplicationDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly INotificationService _notifications;
    private readonly IAdminService _admin;
    private readonly ILogger<ExamRightsService> _logger;

    public ExamRightsService(
        IApplicationDbContext db,
        ICurrentUserService currentUser,
        INotificationService notifications,
        IAdminService admin,
        ILogger<ExamRightsService> logger)
    {
        _db = db;
        _currentUser = currentUser;
        _notifications = notifications;
        _admin = admin;
        _logger = logger;
    }

    public async Task<ExamSalePermissionDto> GetMyPermissionAsync(CancellationToken ct) =>
        await PermissionAsync(_currentUser.RequireUserId(), ct);

    private async Task<ExamSalePermissionDto> PermissionAsync(Guid userId, CancellationToken ct)
    {
        var requestedAt = await _db.Users.Where(u => u.Id == userId).Select(u => u.ExamSalesRequestedAt).FirstOrDefaultAsync(ct);
        return new ExamSalePermissionDto(await _db.HasExamSalesAsync(userId, ct), requestedAt);
    }

    public async Task<ExamSalePermissionDto> RequestPermissionAsync(CancellationToken ct)
    {
        var user = await LoadUserAsync(_currentUser.RequireUserId(), ct);
        if (user.ExamSalesAllowedAt is null && !_currentUser.IsAdmin)
        {
            if (user.ExamSalesRequestedAt > DateTime.UtcNow.AddDays(-7))
            {
                throw new ConflictException("Sorğunuz göndərilib. Administrator baxandan sonra bildiriş alacaqsınız.");
            }

            user.ExamSalesRequestedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            await _notifications.NotifyAdminsAsync(
                "Müəllim sınaq satmaq istəyir",
                $"{user.FullName} ({user.Email}) sınaq satışı üçün icazə istəyir.", "/admin/istifadeciler", ct);
        }

        return await PermissionAsync(user.Id, ct);
    }

    public async Task<ExamSalePermissionDto> SetPermissionAsync(Guid userId, bool allowed, CancellationToken ct)
    {
        var user = await LoadUserAsync(userId, ct);
        if (allowed != user.ExamSalesAllowedAt is not null)
        {
            user.ExamSalesAllowedAt = allowed ? DateTime.UtcNow : null;
            user.ExamSalesRequestedAt = null;
            _db.AddNotification(
                userId, NotificationKinds.Message,
                allowed ? "Sınaq satışı icazəniz verildi" : "Sınaq satışı icazəniz dayandırıldı",
                allowed
                    ? "Adi sınaqlarınıza qiymət qoya bilərsiniz. Yalnız öz tərtib etdiyiniz sınaqları satın."
                    : "Pullu sınaqlarınız satılmır. Əvvəl alanlar onlardan istifadə etməyə davam edir.",
                "/panel/sinaqlarim");
            await _db.SaveChangesAsync(ct);
            _logger.LogInformation(
                "Sınaq satışı icazəsi: {Allowed}. UserId: {UserId}, Admin: {AdminId}", allowed, userId, _currentUser.UserId);
        }

        return await PermissionAsync(userId, ct);
    }

    public async Task<ExamOriginDto> GetOriginAsync(Guid examId, CancellationToken ct)
    {
        var authorId = await _db.Exams.Where(e => e.Id == examId).Select(e => (Guid?)e.AuthorId).FirstOrDefaultAsync(ct)
                       ?? throw NotFoundException.For("Sınaq", examId);

        var own = await _db.ExamQuestions.AsNoTracking()
            .Where(q => q.Section!.ExamId == examId)
            .OrderBy(q => q.Section!.OrderIndex).ThenBy(q => q.OrderIndex)
            .Select(q => new { q.QuestionText, q.Options })
            .ToListAsync(ct);

        // Müəllimin öz sınaqları (nüsxə, düzəldilmiş variant) köçürmə sayılmır.
        var others = await _db.ExamQuestions.AsNoTracking()
            .Where(q => q.Section!.Exam!.AuthorId != authorId)
            .Select(q => new { q.Section!.ExamId, q.QuestionText, q.Options })
            .ToListAsync(ct);

        var found = ExamSimilarity.Find(
                own.Select(q => ExamSimilarity.Words(q.QuestionText, q.Options)).ToList(),
                others.Select(q => (q.ExamId, ExamSimilarity.Words(q.QuestionText, q.Options))).ToList())
            .OrderByDescending(x => x.Value.Count).Take(5).ToDictionary(x => x.Key, x => x.Value);

        var ids = found.Keys.ToList();
        var exams = await _db.Exams.AsNoTracking().Where(e => ids.Contains(e.Id))
            .Select(e => new { e.Id, e.Name, Author = e.Author!.FullName, e.CreatedAt, e.IsPrivate })
            .ToListAsync(ct);

        return new ExamOriginDto(
            own.Count,
            exams.Select(e => new SimilarExamDto(
                    e.Id, e.Name, e.Author, e.CreatedAt, e.IsPrivate, found[e.Id].Select(n => n + 1).ToList()))
                .OrderByDescending(e => e.Questions.Count).ToList(),
            await _db.ExamReports.CountAsync(r => r.ExamId == examId, ct),
            await PermissionAsync(authorId, ct));
    }

    public async Task ReportAsync(Guid examId, ReportExamRequest request, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var text = request.Text.Trim();
        if (text.Length is < 10 or > MaxText)
        {
            throw new ValidationFailedException("text", $"Şikayətin səbəbini yazın (10–{MaxText} simvol).");
        }

        var exam = await _db.Exams.AsNoTracking()
                       .FirstOrDefaultAsync(e => e.Id == examId && e.Status == ExamStatus.Approved && !e.IsPrivate, ct)
                   ?? throw NotFoundException.For("Sınaq", examId);
        if (exam.AuthorId == userId)
        {
            throw new BadRequestException("Bu, öz sınağınızdır.");
        }

        var open = await _db.ExamReports.Where(r => r.UserId == userId && r.ResolvedAt == null).Select(r => r.ExamId).ToListAsync(ct);
        if (open.Contains(examId))
        {
            throw new ConflictException("Bu sınaqla bağlı şikayətiniz artıq göndərilib, baxılır.");
        }

        if (open.Count >= MaxOpenReportsPerUser)
        {
            throw new ConflictException("Əvvəlki şikayətlərinizə hələ baxılır. Bir az sonra yazın.");
        }

        _db.ExamReports.Add(new ExamReport { ExamId = examId, UserId = userId, Text = text });
        await _db.SaveChangesAsync(ct);
        await _notifications.NotifyAdminsAsync(
            "Sınaqla bağlı şikayət", $"«{exam.Name}»: {(text.Length > 300 ? text[..300] + "…" : text)}", "/admin/sinaqlar", ct);
    }

    public async Task<IReadOnlyList<ExamReportDto>> GetOpenReportsAsync(CancellationToken ct) =>
        await _db.ExamReports.AsNoTracking()
            .Where(r => r.ResolvedAt == null)
            .OrderBy(r => r.CreatedAt)
            .Select(r => new ExamReportDto(
                r.Id, r.ExamId, r.Exam!.Name, r.Exam.Author!.FullName, r.User!.FullName, r.User.Email ?? string.Empty, r.Text, r.CreatedAt))
            .ToListAsync(ct);

    public async Task ResolveReportAsync(Guid reportId, bool hide, CancellationToken ct)
    {
        var report = await _db.ExamReports.Include(r => r.Exam).FirstOrDefaultAsync(r => r.Id == reportId, ct)
                     ?? throw NotFoundException.For("Şikayət", reportId);
        if (report.ResolvedAt is not null)
        {
            throw new ConflictException("Bu şikayətə artıq baxılıb.");
        }

        if (hide && report.Exam!.Status != ExamStatus.Rejected)
        {
            await _admin.RejectExamAsync(
                report.ExamId,
                new RejectExamRequest { Reason = "Müəllif hüququ ilə bağlı şikayət gəlib. Sualların mənbəyi ilə bağlı bizə yazın." },
                ct);
        }

        // Gizlədiləndə həmin sınağın bütün açıq şikayətləri bağlanır.
        var closing = hide
            ? await _db.ExamReports.Where(r => r.ExamId == report.ExamId && r.ResolvedAt == null).ToListAsync(ct)
            : new List<ExamReport> { report };
        foreach (var item in closing)
        {
            item.ResolvedAt = DateTime.UtcNow;
            _db.AddNotification(
                item.UserId, NotificationKinds.Message, "Şikayətinizə baxıldı",
                $"«{report.Exam!.Name}»: " + (hide ? "sınaq saytdan götürüldü. Təşəkkür edirik." : "yoxladıq, sınaq saytda qalır."), null);
        }

        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Şikayət bağlandı. ReportId: {ReportId}, Gizlədildi: {Hide}", reportId, hide);
    }

    private async Task<ApplicationUser> LoadUserAsync(Guid id, CancellationToken ct) =>
        await _db.Users.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw NotFoundException.For("İstifadəçi", id);
}
