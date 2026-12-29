using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Contracts.Resources;
using MimeduAz.Contracts.Verification;
using MimeduAz.Domain.Constants;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

public interface ITeacherVerificationService
{
    /// <summary>Cari istifadəçinin müraciəti; göndərməyibsə null.</summary>
    Task<TeacherVerificationDto?> GetMineAsync(CancellationToken ct);
    Task<TeacherVerificationDto> SubmitAsync(
        SubmitTeacherVerificationRequest request, ResourceFileUpload file, CancellationToken ct);
    Task<IReadOnlyList<AdminTeacherVerificationDto>> GetAllAsync(CancellationToken ct);
    Task<StoredFile> GetDocumentAsync(Guid id, CancellationToken ct);
    Task<AdminTeacherVerificationDto> ApproveAsync(Guid id, CancellationToken ct);
    Task<AdminTeacherVerificationDto> UpdateSubjectsAsync(
        Guid id, UpdateVerificationSubjectsRequest request, CancellationToken ct);
    Task<AdminTeacherVerificationDto> SetVideoCheckAsync(Guid id, bool done, CancellationToken ct);

    /// <summary>Müraciəti rədd edir; artıq təsdiqlənibsə təsdiqi ləğv edir.</summary>
    Task<AdminTeacherVerificationDto> RejectAsync(Guid id, string? reason, CancellationToken ct);

    /// <summary>Hesab silinəndə müraciət və sənəd də silinir.</summary>
    Task RemoveForUserAsync(Guid userId, CancellationToken ct);
}

public sealed class TeacherVerificationService : ITeacherVerificationService
{
    /// <summary>"uploads/" altında DEYİL — /uploads/... ünvanı hamıya açıqdır, sənəd isə məxfidir.</summary>
    private const string Folder = "private/verifications";
    private const long MaxBytes = 10 * 1024 * 1024;

    private readonly IApplicationDbContext _db;
    private readonly IFileStorageService _files;
    private readonly ICurrentUserService _currentUser;
    private readonly INotificationService _notifications;
    private readonly ILogger<TeacherVerificationService> _logger;

    public TeacherVerificationService(
        IApplicationDbContext db,
        IFileStorageService files,
        ICurrentUserService currentUser,
        INotificationService notifications,
        ILogger<TeacherVerificationService> logger)
    {
        _db = db;
        _files = files;
        _currentUser = currentUser;
        _notifications = notifications;
        _logger = logger;
    }

    public async Task<TeacherVerificationDto?> GetMineAsync(CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var item = await _db.TeacherVerifications.AsNoTracking().FirstOrDefaultAsync(v => v.UserId == userId, ct);
        return item is null ? null : ToDto(item);
    }

    public async Task<TeacherVerificationDto> SubmitAsync(
        SubmitTeacherVerificationRequest request, ResourceFileUpload file, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var existing = await _db.TeacherVerifications.FirstOrDefaultAsync(v => v.UserId == userId, ct);

        if (existing?.Status == TeacherVerificationStatus.Approved)
        {
            throw new ConflictException("Siz artıq təsdiqlənmisiniz.");
        }

        if (existing?.Status == TeacherVerificationStatus.Pending)
        {
            throw new ConflictException("Sənədiniz artıq yoxlanılır. Nəticəni gözləyin.");
        }

        // Video zəng üçün müəllimlə əlaqə saxlanılır.
        if (!await _db.Users.AnyAsync(u => u.Id == userId && u.PhoneNumber != null && u.PhoneNumber != "", ct))
        {
            throw new BadRequestException("Sizinlə əlaqə saxlamaq üçün əvvəlcə nömrənizi yazın.");
        }

        var extension = await DetectExtensionAsync(file, ct);

        // Ad saxlanmır: istifadəçinin fayl adında şəxsi məlumat ola bilər.
        var path = await _files.SaveAsync(file.Content, "sened" + extension, ct, Folder);
        var oldPath = existing?.FilePath;

        var item = existing ?? new TeacherVerification { UserId = userId };
        item.FullName = request.FullName.Trim();
        item.Subject = request.Subject.Trim();
        item.ExtraSubjects = null;
        item.VideoCheckedAt = null;
        item.School = Clean(request.School);
        item.Note = Clean(request.Note);
        item.DocumentType = request.DocumentType;
        item.FilePath = path;
        item.Status = TeacherVerificationStatus.Pending;
        item.RejectionReason = null;
        item.CreatedAt = DateTime.UtcNow;
        item.DecidedAt = null;

        if (existing is null)
        {
            _db.TeacherVerifications.Add(item);
        }

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Eyni anda iki dəfə göndərilib: ikinci sənəd sahibsiz qalmasın.
            await TryDeleteFileAsync(path, CancellationToken.None);
            throw new ConflictException("Sənədiniz artıq yoxlanılır. Nəticəni gözləyin.");
        }

        if (oldPath is not null)
        {
            await TryDeleteFileAsync(oldPath, ct);
        }

        await _notifications.NotifyAdminsOfPendingVerificationAsync(item, ct);
        return ToDto(item);
    }

    public async Task<IReadOnlyList<AdminTeacherVerificationDto>> GetAllAsync(CancellationToken ct)
    {
        var items = await _db.TeacherVerifications.Include(v => v.User).ToListAsync(ct);

        // Qərar anında saxlama xidməti cavab verməyibsə, sənəd burada yenidən silinir.
        foreach (var item in items.Where(v => v.Status != TeacherVerificationStatus.Pending && v.FilePath is not null))
        {
            await DeleteDocumentAsync(item, ct);
        }

        return items
            .OrderBy(v => v.Status == TeacherVerificationStatus.Pending ? 0 : 1)
            .ThenByDescending(v => v.DecidedAt ?? v.CreatedAt)
            .Select(ToAdminDto)
            .ToList();
    }

    public async Task<StoredFile> GetDocumentAsync(Guid id, CancellationToken ct)
    {
        var item = await _db.TeacherVerifications.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id, ct)
                   ?? throw NotFoundException.For("Müraciət", id);

        if (item.FilePath is null || item.Status != TeacherVerificationStatus.Pending)
        {
            throw new NotFoundException("Qərar verildikdən sonra sənəd silinir.");
        }

        try
        {
            return new StoredFile(await _files.GetAsync(item.FilePath, ct), "sened" + Path.GetExtension(item.FilePath));
        }
        catch (FileNotFoundException)
        {
            throw new NotFoundException("Sənəd tapılmadı. Müraciəti rədd edib yenidən yükləməsini istəyin.");
        }
    }

    public async Task<AdminTeacherVerificationDto> ApproveAsync(Guid id, CancellationToken ct)
    {
        var item = await LoadAsync(id, ct);
        if (item.Status != TeacherVerificationStatus.Pending)
        {
            throw new ConflictException("Bu müraciətə artıq baxılıb.");
        }

        item.Status = TeacherVerificationStatus.Approved;
        item.RejectionReason = null;
        item.DecidedAt = DateTime.UtcNow;
        item.User!.TeacherVerifiedAt = item.DecidedAt;
        _db.AddNotification(
            item.UserId, NotificationKinds.Verification, "Müəllim təsdiqiniz tamamlandı",
            ApprovedText(item),
            "/panel/tesdiq");
        await _db.SaveChangesAsync(ct);

        await DeleteDocumentAsync(item, ct);
        _notifications.NotifyTeacherOfVerification(item);
        return ToAdminDto(item);
    }

    private static string FolderText(TeacherVerification item)
    {
        var subjects = string.Join(", ", FolderTeacherRules.SubjectsOf(item));
        return item.VideoCheckedAt is null
            ? "Müəllim qovluğuna qoşulmaq üçün sizinlə qısa video zəng edəcəyik."
            : $"{subjects} üzrə müəllim qovluğuna qoşula bilərsiniz.";
    }

    /// <summary>Təsdiq bildirişi və e-poçtu: diplom təsdiqi və qovluğa növbəti addım.</summary>
    public static string ApprovedText(TeacherVerification item) =>
        $"Diplomunuz təsdiqləndi. Təsdiqlənmiş fənniniz: {string.Join(", ", FolderTeacherRules.SubjectsOf(item))}. "
        + FolderText(item);

    public async Task<AdminTeacherVerificationDto> SetVideoCheckAsync(Guid id, bool done, CancellationToken ct)
    {
        var item = await LoadAsync(id, ct);
        if (item.Status == TeacherVerificationStatus.Rejected)
        {
            throw new ConflictException("Müraciət rədd edilib.");
        }

        if (done == item.VideoCheckedAt is not null)
        {
            return ToAdminDto(item);
        }

        item.VideoCheckedAt = done ? DateTime.UtcNow : null;
        if (done && item.Status == TeacherVerificationStatus.Approved)
        {
            _db.AddNotification(
                item.UserId, NotificationKinds.Verification, "Müəllim qovluğu sizin üçün açıqdır",
                FolderText(item), "/qovluqlar");
        }

        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Video zəng qeydi: {Done}. Müraciət: {Id}, Admin: {AdminId}", done, id, _currentUser.UserId);
        if (!done)
        {
            await NotifyOpenFoldersAsync(item, ct);
        }

        return ToAdminDto(item);
    }

    public async Task<AdminTeacherVerificationDto> UpdateSubjectsAsync(
        Guid id, UpdateVerificationSubjectsRequest request, CancellationToken ct)
    {
        var item = await LoadAsync(id, ct);
        if (item.Status == TeacherVerificationStatus.Rejected)
        {
            throw new ConflictException("Müraciət rədd edilib.");
        }

        var before = FolderTeacherRules.SubjectsOf(item);
        var joined = string.Join('\n', request.ExtraSubjects
            .Select(s => s.Replace('\n', ' ').Trim())
            .Where(s => s.Length > 0 && !s.Equals(item.Subject.Trim(), StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase));
        if (joined.Length > 500)
        {
            throw new ValidationFailedException("extraSubjects", "Fənlər çox uzundur.");
        }

        item.ExtraSubjects = joined.Length == 0 ? null : joined;
        var added = FolderTeacherRules.SubjectsOf(item).Except(before, StringComparer.OrdinalIgnoreCase).ToList();
        if (added.Count > 0 && item.Status == TeacherVerificationStatus.Approved)
        {
            _db.AddNotification(
                item.UserId, NotificationKinds.Verification, "Təsdiqlənmiş fənniniz əlavə olundu",
                FolderText(item), "/qovluqlar");
        }

        await _db.SaveChangesAsync(ct);
        return ToAdminDto(item);
    }

    /// <summary>Saytda giriş dərhal bağlanır, Drive-dan isə admin əl ilə çıxarmalıdır.</summary>
    private async Task NotifyOpenFoldersAsync(TeacherVerification item, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var open = await _db.FolderMemberships
            .Where(m => m.UserId == item.UserId && m.ExpiresAt > now)
            .Select(m => new { m.Folder!.Name, m.DriveEmail })
            .ToListAsync(ct);
        foreach (var m in open)
        {
            await _notifications.NotifyAdminsAsync(
                "Təsdiq ləğv olundu — qovluq bağlandı",
                $"{item.FullName} ({m.DriveEmail ?? item.User!.Email}) — «{m.Name}». Saytda girişi bağlandı. Drive girişi varsa, onu da bağlayın.",
                "/admin/qovluqlar", ct);
        }
    }

    public async Task<AdminTeacherVerificationDto> RejectAsync(Guid id, string? reason, CancellationToken ct)
    {
        var item = await LoadAsync(id, ct);
        if (item.Status == TeacherVerificationStatus.Rejected)
        {
            throw new ConflictException("Bu müraciətə artıq baxılıb.");
        }

        var cleaned = Clean(reason);
        if (cleaned is null)
        {
            throw new ValidationFailedException("reason", "Rədd səbəbini yazın — müəllim nəyi düzəltməli olduğunu bilsin.");
        }

        if (cleaned.Length > 500)
        {
            throw new ValidationFailedException("reason", "Səbəb 500 simvoldan uzun ola bilməz.");
        }

        item.Status = TeacherVerificationStatus.Rejected;
        item.RejectionReason = cleaned;
        item.DecidedAt = DateTime.UtcNow;
        item.VideoCheckedAt = null;
        item.User!.TeacherVerifiedAt = null;
        _db.AddNotification(
            item.UserId, NotificationKinds.Verification, "Müəllim təsdiqi: düzəliş lazımdır",
            $"Səbəb: {cleaned} Sənədi yenidən göndərə bilərsiniz.", "/panel/tesdiq");
        await _db.SaveChangesAsync(ct);

        await NotifyOpenFoldersAsync(item, ct);
        await DeleteDocumentAsync(item, ct);
        _notifications.NotifyTeacherOfVerification(item);
        return ToAdminDto(item);
    }

    public async Task RemoveForUserAsync(Guid userId, CancellationToken ct)
    {
        var item = await _db.TeacherVerifications.Include(v => v.User).FirstOrDefaultAsync(v => v.UserId == userId, ct);
        if (item is null)
        {
            return;
        }

        var path = item.FilePath;
        item.User!.TeacherVerifiedAt = null;
        _db.TeacherVerifications.Remove(item);
        await _db.SaveChangesAsync(ct);

        if (path is not null)
        {
            await TryDeleteFileAsync(path, ct);
        }
    }

    private async Task<TeacherVerification> LoadAsync(Guid id, CancellationToken ct) =>
        await _db.TeacherVerifications.Include(v => v.User).FirstOrDefaultAsync(v => v.Id == id, ct)
        ?? throw NotFoundException.For("Müraciət", id);

    /// <summary>Yol yalnız fayl həqiqətən silinəndən sonra bazadan çıxır — sənəd unudulub qalmasın.</summary>
    private async Task DeleteDocumentAsync(TeacherVerification item, CancellationToken ct)
    {
        if (item.FilePath is not null && await TryDeleteFileAsync(item.FilePath, ct))
        {
            item.FilePath = null;
            await _db.SaveChangesAsync(ct);
        }
    }

    private async Task<bool> TryDeleteFileAsync(string path, CancellationToken ct)
    {
        try
        {
            await _files.DeleteAsync(path, ct);
            if (!await _files.ExistsAsync(path, ct))
            {
                return true;
            }

            _logger.LogWarning("Təsdiq sənədi silinmədi: {Path}", path);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Təsdiq sənədi silinmədi: {Path}", path);
        }

        return false;
    }

    /// <summary>Formatı addan yox, məzmunun ilk baytlarından müəyyən edir.</summary>
    private static async Task<string> DetectExtensionAsync(ResourceFileUpload file, CancellationToken ct)
    {
        if (file.Length <= 0)
        {
            throw new ValidationFailedException("file", "Sənədin şəklini seçin.");
        }

        if (file.Length > MaxBytes)
        {
            throw new ValidationFailedException("file", "Sənəd 10 MB-dan böyük ola bilməz.");
        }

        var head = new byte[12];
        var read = await file.Content.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, ct);
        file.Content.Position = 0;

        if (read == head.Length)
        {
            if (head.AsSpan().StartsWith("%PDF"u8)) return ".pdf";
            if (head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF) return ".jpg";
            if (head[0] == 0x89 && head.AsSpan(1).StartsWith("PNG"u8)) return ".png";
            if (head.AsSpan().StartsWith("RIFF"u8) && head.AsSpan(8).StartsWith("WEBP"u8)) return ".webp";
        }

        throw new ValidationFailedException("file", "Yalnız şəkil (JPG, PNG) və ya PDF göndərin.");
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static TeacherVerificationDto ToDto(TeacherVerification v) => new(
        v.Id, v.FullName, v.Subject, v.School, v.Note, v.DocumentType, v.Status, v.RejectionReason,
        v.CreatedAt, v.DecidedAt, FolderTeacherRules.SubjectsOf(v), v.VideoCheckedAt);

    private static AdminTeacherVerificationDto ToAdminDto(TeacherVerification v) => new(
        v.Id, v.UserId, v.User?.FullName ?? string.Empty, v.User?.Email ?? string.Empty, v.User?.PhoneNumber, v.FullName, v.Subject,
        v.School, v.Note, v.DocumentType, v.Status, v.RejectionReason, v.FilePath is not null,
        v.CreatedAt, v.DecidedAt, FolderTeacherRules.SubjectsOf(v), v.VideoCheckedAt);
}

public static class TeacherVerificationRules
{
    /// <summary>Moderasiyada: təsdiqsiz müəllimin ödənişli materialı satışa çıxmamalıdır (Admin istisna).</summary>
    public static async Task EnsureAuthorCanSellAsync(this IApplicationDbContext db, Guid authorId, CancellationToken ct)
    {
        var allowed = await db.Users.AnyAsync(u => u.Id == authorId && u.TeacherVerifiedAt != null, ct)
            || await db.UserRoles.AnyAsync(
                ur => ur.UserId == authorId && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == AppRoles.Admin), ct);
        if (!allowed)
        {
            throw new ConflictException(
                "Müəllim hələ təsdiqdən keçməyib. «Sənəd istə» düyməsi ilə ondan diplom istəyin.");
        }
    }

    /// <summary>Ödənişli material və sınaq satmaq üçün ixtisas təsdiqi lazımdır (bank tələbi).</summary>
    public static async Task EnsureCanSellAsync(
        this IApplicationDbContext db, ICurrentUserService currentUser, CancellationToken ct)
    {
        if (currentUser.IsAdmin)
        {
            return;
        }

        var userId = currentUser.RequireUserId();
        if (!await db.Users.AnyAsync(u => u.Id == userId && u.TeacherVerifiedAt != null, ct))
        {
            throw new ForbiddenException(
                "Ödənişli material satmaq üçün əvvəlcə müəllim təsdiqindən keçin: mimedu.az → Müəllim paneli → Müəllim təsdiqi.");
        }
    }
}
