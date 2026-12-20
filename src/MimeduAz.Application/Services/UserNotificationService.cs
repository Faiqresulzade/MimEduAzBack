using Microsoft.EntityFrameworkCore;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Contracts.Notifications;
using MimeduAz.Domain.Constants;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

public static class UserNotificationExtensions
{
    /// <summary>Bildirişi əlavə edir; bazaya çağıranın SaveChanges-i ilə (əməliyyatla birlikdə) yazılır.</summary>
    public static void AddNotification(
        this IApplicationDbContext db, Guid userId, string kind, string title, string body, string? link) =>
        db.UserNotifications.Add(new UserNotification
        {
            UserId = userId,
            Kind = kind,
            Title = title.Length > 200 ? title[..200] : title,
            Body = body.Length > 2000 ? body[..2000] : body,
            Link = link
        });
}

public interface IUserNotificationService
{
    Task<IReadOnlyList<NotificationDto>> GetMineAsync(CancellationToken ct);
    Task<UnreadCountDto> GetUnreadCountAsync(CancellationToken ct);
    Task MarkAllReadAsync(CancellationToken ct);
    Task SendMessageAsync(Guid userId, SendMessageRequest request, CancellationToken ct);

    /// <summary>Müəllimdən ixtisas sənədi istəyir (sayt bildirişi + e-poçt).</summary>
    Task<SellerStatusDto> RequestVerificationAsync(Guid userId, CancellationToken ct);
    Task<IReadOnlyList<SellerStatusDto>> GetSellerStatusesAsync(CancellationToken ct);
}

public sealed class UserNotificationService : IUserNotificationService
{
    private const int PageSize = 50;
    private const int MaxMessageLength = 1000;

    private readonly IApplicationDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly INotificationService _emails;

    public UserNotificationService(
        IApplicationDbContext db, ICurrentUserService currentUser, INotificationService emails)
    {
        _db = db;
        _currentUser = currentUser;
        _emails = emails;
    }

    public async Task<IReadOnlyList<NotificationDto>> GetMineAsync(CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        return await _db.UserNotifications
            .AsNoTracking()
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt)
            .Take(PageSize)
            .Select(n => new NotificationDto(n.Id, n.Kind, n.Title, n.Body, n.Link, n.CreatedAt, n.ReadAt != null))
            .ToListAsync(ct);
    }

    public async Task<UnreadCountDto> GetUnreadCountAsync(CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        return new UnreadCountDto(
            await _db.UserNotifications.CountAsync(n => n.UserId == userId && n.ReadAt == null, ct));
    }

    public async Task MarkAllReadAsync(CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var unread = await _db.UserNotifications
            .Where(n => n.UserId == userId && n.ReadAt == null)
            .ToListAsync(ct);
        foreach (var item in unread)
        {
            item.ReadAt = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task SendMessageAsync(Guid userId, SendMessageRequest request, CancellationToken ct)
    {
        var text = request.Text.Trim();
        if (text.Length is 0 or > MaxMessageLength)
        {
            throw new ValidationFailedException("text", $"Mesaj 1–{MaxMessageLength} simvol olmalıdır.");
        }

        var user = await LoadUserAsync(userId, ct);
        const string title = "mimedu.az administratorundan mesaj";
        _db.AddNotification(userId, NotificationKinds.Message, title, text, null);
        await _db.SaveChangesAsync(ct);
        _emails.EmailUser(user, title, text, "/bildirisler");
    }

    public async Task<SellerStatusDto> RequestVerificationAsync(Guid userId, CancellationToken ct)
    {
        var user = await LoadUserAsync(userId, ct);
        if (user.TeacherVerifiedAt is not null)
        {
            throw new ConflictException("Bu müəllim artıq təsdiqlənib. Səhifəni yeniləyin.");
        }

        var status = (await LoadStatusesAsync(userId, ct)).FirstOrDefault();
        if (status?.Verification == TeacherVerificationStatus.Pending)
        {
            throw new ConflictException("Müəllim sənədini artıq göndərib. «Müəllim təsdiqi» bölməsində baxın.");
        }

        if (status?.RequestedAt > DateTime.UtcNow.AddHours(-24))
        {
            throw new ConflictException("Sorğu son 24 saatda göndərilib. Sabah yenidən xatırlada bilərsiniz.");
        }

        const string title = "Ödənişli materialınız üçün təsdiq lazımdır";
        const string body =
            "Materialınızı satışa çıxarmaq üçün bir dəfə müəllim təsdiqindən keçin: diplomun şəkli kifayətdir, "
            + "2–3 dəqiqə çəkir. Sənədi yalnız administrator görür və yoxlamadan sonra silinir. Təsdiqdən sonra "
            + "materialınıza baxılacaq, onu yenidən yükləmək lazım deyil.";
        _db.AddNotification(userId, NotificationKinds.VerificationRequest, title, body, "/panel/tesdiq");
        await _db.SaveChangesAsync(ct);
        _emails.EmailUser(user, title, body, "/panel/tesdiq");

        return (await LoadStatusesAsync(userId, ct)).Single();
    }

    public Task<IReadOnlyList<SellerStatusDto>> GetSellerStatusesAsync(CancellationToken ct) =>
        LoadStatusesAsync(null, ct);

    private async Task<IReadOnlyList<SellerStatusDto>> LoadStatusesAsync(Guid? userId, CancellationToken ct)
    {
        var requests = await _db.UserNotifications
            .AsNoTracking()
            .Where(n => n.Kind == NotificationKinds.VerificationRequest && (userId == null || n.UserId == userId))
            .Select(n => new { n.UserId, n.CreatedAt, n.ReadAt })
            .ToListAsync(ct);
        var latest = requests
            .GroupBy(r => r.UserId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.CreatedAt).First());

        var verifications = await _db.TeacherVerifications
            .AsNoTracking()
            .Where(v => userId == null || v.UserId == userId)
            .Select(v => new { v.UserId, v.Status })
            .ToDictionaryAsync(v => v.UserId, v => v.Status, ct);

        return latest.Keys
            .Union(verifications.Keys)
            .Select(id =>
            {
                var request = latest.GetValueOrDefault(id);
                return new SellerStatusDto(
                    id,
                    request?.CreatedAt,
                    request?.ReadAt,
                    verifications.TryGetValue(id, out var status) ? status : null);
            })
            .ToList();
    }

    private async Task<ApplicationUser> LoadUserAsync(Guid userId, CancellationToken ct) =>
        await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
        ?? throw NotFoundException.For("İstifadəçi", userId);
}
