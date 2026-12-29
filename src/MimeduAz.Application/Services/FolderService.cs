using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Options;
using MimeduAz.Application.Common.Utilities;
using MimeduAz.Contracts.Folders;
using MimeduAz.Domain.Constants;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

public interface IFolderService
{
    Task<IReadOnlyList<FolderDto>> GetPublishedAsync(CancellationToken ct);
    Task<FolderDto> GetByIdAsync(Guid id, CancellationToken ct);

    /// <summary>Cari istifadəçinin nə vaxtsa aldığı qovluqlar (bitmişlər də).</summary>
    Task<IReadOnlyList<FolderDto>> GetMineAsync(CancellationToken ct);
    Task<FolderDto> UpdateDriveEmailAsync(Guid id, UpdateDriveEmailRequest request, CancellationToken ct);

    Task<IReadOnlyList<AdminFolderDto>> GetAllAsync(CancellationToken ct);
    Task<AdminFolderDto> CreateAsync(SaveFolderRequest request, CancellationToken ct);
    Task<AdminFolderDto> UpdateAsync(Guid id, SaveFolderRequest request, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
    Task<AdminFolderDto> SetPosterAsync(Guid id, FolderPosterUpload poster, CancellationToken ct);
    Task<AdminFolderDto> RemovePosterAsync(Guid id, CancellationToken ct);
    Task<FolderMembersDto> GetMembersAsync(Guid id, CancellationToken ct);
    Task GrantAsync(Guid id, GrantFolderRequest request, CancellationToken ct);
    Task RemoveMemberAsync(Guid id, Guid membershipId, CancellationToken ct);

    /// <summary>Fon işi: bitməyə 3 gün qalanlara xatırlatma, bitənlərdə müəllimə və adminə bildiriş.</summary>
    Task ProcessExpirationsAsync(CancellationToken ct);
}

public static class FolderAccess
{
    /// <summary>Giriş açılanda müəllimə yazılan mətn.</summary>
    public static string MemberText(FolderMembership membership) =>
        $"Sənədlər qovluğun səhifəsindədir, oradan endirin. Giriş {membership.ExpiresAt.AddHours(4):dd.MM.yyyy} tarixinədəkdir.";

    /// <summary>
    /// Girişi açır və ya uzadır. Aktiv girişdə günlər qalan müddətin üstünə gəlir.
    /// Yadda saxlamaq çağıranın SaveChanges-indədir.
    /// </summary>
    public static async Task<FolderMembership> ExtendFolderAsync(
        this IApplicationDbContext db, Guid folderId, Guid userId, int days, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var membership = await db.FolderMemberships
            .FirstOrDefaultAsync(m => m.FolderId == folderId && m.UserId == userId, ct);

        if (membership is null)
        {
            membership = new FolderMembership { FolderId = folderId, UserId = userId, ExpiresAt = now };
            db.FolderMemberships.Add(membership);
        }

        membership.ExpiresAt = (membership.ExpiresAt > now ? membership.ExpiresAt : now).AddDays(days);
        membership.ReminderSent = false;
        membership.ExpiryHandled = false;
        return membership;
    }
}

public sealed class FolderService : IFolderService
{
    private const int ReminderDays = 3;
    private const string PosterFolder = "uploads/folders";

    private readonly IApplicationDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly INotificationService _emails;
    private readonly IFileStorageService _files;
    private readonly IPosterImageProcessor _posters;
    private readonly FileStorageOptions _storage;
    private readonly ILogger<FolderService> _logger;

    public FolderService(
        IApplicationDbContext db,
        ICurrentUserService currentUser,
        INotificationService emails,
        IFileStorageService files,
        IPosterImageProcessor posters,
        IOptions<FileStorageOptions> storage,
        ILogger<FolderService> logger)
    {
        _db = db;
        _currentUser = currentUser;
        _emails = emails;
        _files = files;
        _posters = posters;
        _storage = storage.Value;
        _logger = logger;
    }

    public async Task<IReadOnlyList<FolderDto>> GetPublishedAsync(CancellationToken ct)
    {
        if (_currentUser.IsPupil) return Array.Empty<FolderDto>();

        var folders = await _db.TeacherFolders
            .AsNoTracking()
            .Where(f => f.IsPublished)
            .OrderBy(f => f.CreatedAt)
            .ToListAsync(ct);
        return await ToDtosAsync(folders, ct);
    }

    public async Task<FolderDto> GetByIdAsync(Guid id, CancellationToken ct)
    {
        var folder = await _db.TeacherFolders.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, ct)
                     ?? throw NotFoundException.For("Qovluq", id);
        var dto = (await ToDtosAsync(new[] { folder }, ct))[0];

        if (!dto.HasAccess) _currentUser.EnsureNotPupil();

        // Satışdan çıxarılsa da, müddəti bitməmiş üzv istifadə etməyə davam edir.
        if (!folder.IsPublished && !dto.HasAccess && !_currentUser.IsAdmin)
        {
            throw NotFoundException.For("Qovluq", id);
        }

        return dto;
    }

    public async Task<IReadOnlyList<FolderDto>> GetMineAsync(CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var folders = await _db.TeacherFolders
            .AsNoTracking()
            .Where(f => f.Memberships.Any(m => m.UserId == userId))
            .OrderBy(f => f.CreatedAt)
            .ToListAsync(ct);
        return await ToDtosAsync(folders, ct);
    }

    public async Task<FolderDto> UpdateDriveEmailAsync(Guid id, UpdateDriveEmailRequest request, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var membership = await _db.FolderMemberships
            .Include(m => m.User)
            .Include(m => m.Folder)
            .FirstOrDefaultAsync(m => m.FolderId == id && m.UserId == userId && m.ExpiresAt > DateTime.UtcNow, ct)
            ?? throw NotFoundException.For("Giriş", id);
        await _db.EnsureFolderTeacherAsync(userId, membership.Folder!.Subject, ct);

        var email = request.Email.Trim().ToLowerInvariant();
        if (membership.DriveEmail != email)
        {
            var first = membership.DriveEmail is null;
            membership.DriveEmail = email;
            await _db.SaveChangesAsync(ct);
            await _emails.NotifyAdminsAsync(
                first ? "Drive girişi verin" : "Müəllim Gmail-ini dəyişdi — Drive-ı yeniləyin",
                $"{membership.User!.FullName} — «{membership.Folder!.Name}»: {email}",
                "/admin/qovluqlar", ct);
        }

        return await GetByIdAsync(id, ct);
    }

    public async Task<IReadOnlyList<AdminFolderDto>> GetAllAsync(CancellationToken ct)
    {
        var folders = await _db.TeacherFolders.AsNoTracking().OrderBy(f => f.CreatedAt).ToListAsync(ct);
        var result = new List<AdminFolderDto>(folders.Count);
        foreach (var folder in folders)
        {
            result.Add(await ToAdminDtoAsync(folder, ct));
        }

        return result;
    }

    public async Task<AdminFolderDto> CreateAsync(SaveFolderRequest request, CancellationToken ct)
    {
        var folder = new TeacherFolder();
        Apply(folder, request);
        _db.TeacherFolders.Add(folder);
        await _db.SaveChangesAsync(ct);
        return await ToAdminDtoAsync(folder, ct);
    }

    public async Task<AdminFolderDto> UpdateAsync(Guid id, SaveFolderRequest request, CancellationToken ct)
    {
        var folder = await LoadAsync(id, ct);
        var priceChanged = folder.Price != request.Price;
        Apply(folder, request);

        if (priceChanged)
        {
            // Səbətdə gözləyənlər köhnə qiymətlə ödəməsin.
            var waiting = await _db.CartItems
                .Where(i => i.ItemType == CatalogItemType.Folder && i.ItemId == id)
                .ToListAsync(ct);
            foreach (var item in waiting)
            {
                item.Price = folder.Price;
            }
        }

        await _db.SaveChangesAsync(ct);
        return await ToAdminDtoAsync(folder, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var folder = await LoadAsync(id, ct);
        if (await _db.FolderMemberships.AnyAsync(m => m.FolderId == id, ct)
            || await _db.OrderItems.AnyAsync(i => i.ItemType == CatalogItemType.Folder && i.ItemId == id, ct))
        {
            throw new ConflictException("Bu qovluğun üzvləri və ya satışı var, silinmir. «Saytda göstər»i söndürün.");
        }

        _db.CartItems.RemoveRange(await _db.CartItems
            .Where(i => i.ItemType == CatalogItemType.Folder && i.ItemId == id)
            .ToListAsync(ct));
        _db.TeacherFolders.Remove(folder);
        await _db.SaveChangesAsync(ct);
        await DeleteFileQuietlyAsync(folder.PosterPath, ct);
    }

    public async Task<AdminFolderDto> SetPosterAsync(Guid id, FolderPosterUpload poster, CancellationToken ct)
    {
        if (poster.Length <= 0 || poster.Length > _storage.MaxImageSizeBytes)
        {
            throw new ValidationFailedException(
                "file", $"Şəklin ölçüsü {_storage.MaxImageSizeBytes / (1024 * 1024)} MB-dan çox ola bilməz.");
        }

        if (!_storage.AllowedImageExtensions.Contains(Path.GetExtension(poster.FileName), StringComparer.OrdinalIgnoreCase))
        {
            throw new ValidationFailedException(
                "file", $"Yalnız bu formatlar qəbul olunur: {string.Join(", ", _storage.AllowedImageExtensions)}.");
        }

        var folder = await LoadAsync(id, ct);
        var oldPath = folder.PosterPath;
        using (var compressed = await _posters.CompressAsync(poster.Content, ct))
        {
            // Sıxılmasa (oxunmayan şəkil) orijinal saxlanılır.
            if (compressed is null) poster.Content.Position = 0;
            folder.PosterPath = compressed is null
                ? await _files.SaveAsync(poster.Content, poster.FileName, ct, PosterFolder)
                : await _files.SaveAsync(compressed, Path.GetFileNameWithoutExtension(poster.FileName) + ".webp", ct, PosterFolder);
        }
        await _db.SaveChangesAsync(ct);
        await DeleteFileQuietlyAsync(oldPath, ct);
        return await ToAdminDtoAsync(folder, ct);
    }

    public async Task<AdminFolderDto> RemovePosterAsync(Guid id, CancellationToken ct)
    {
        var folder = await LoadAsync(id, ct);
        var oldPath = folder.PosterPath;
        folder.PosterPath = null;
        await _db.SaveChangesAsync(ct);
        await DeleteFileQuietlyAsync(oldPath, ct);
        return await ToAdminDtoAsync(folder, ct);
    }

    /// <summary>Köhnə faylın qalması əsas əməliyyatı pozmamalıdır — xəta yalnız qeyd olunur.</summary>
    private async Task DeleteFileQuietlyAsync(string? path, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            await _files.DeleteAsync(path, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Qovluğun posteri silinmədi: {Path}", path);
        }
    }

    private static string? PosterUrl(TeacherFolder f) =>
        string.IsNullOrWhiteSpace(f.PosterPath) ? null : "/" + f.PosterPath.TrimStart('/');

    public async Task<FolderMembersDto> GetMembersAsync(Guid id, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var members = await _db.FolderMemberships
            .AsNoTracking()
            .Include(m => m.User)
            .Where(m => m.FolderId == id)
            .OrderBy(m => m.ExpiresAt)
            .ToListAsync(ct);

        var inCarts = await _db.CartItems
            .AsNoTracking()
            .Where(i => i.ItemType == CatalogItemType.Folder && i.ItemId == id && i.Cart!.User != null)
            .OrderByDescending(i => i.AddedAt)
            .Select(i => new { i.Cart!.User!.Id, i.Cart.User.FullName, i.Cart.User.Email, i.Cart.User.PhoneNumber, i.AddedAt })
            .ToListAsync(ct);

        var folder = await LoadAsync(id, ct);
        var teachers = await _db.LoadFolderTeachersAsync(
            members.Select(m => m.UserId).Concat(inCarts.Select(i => i.Id)).ToList(), ct);

        return new FolderMembersDto(
            members.Select(m => new FolderMemberDto(
                m.Id, m.UserId, m.User!.FullName, m.User.Email, m.DriveEmail, m.User.PhoneNumber,
                m.ExpiresAt, m.ExpiresAt > now, teachers[m.UserId].For(folder.Subject))).ToList(),
            inCarts.Select(i => new FolderCartInterestDto(
                i.Id, i.FullName, i.Email, i.PhoneNumber, i.AddedAt, teachers[i.Id].For(folder.Subject))).ToList());
    }

    public async Task GrantAsync(Guid id, GrantFolderRequest request, CancellationToken ct)
    {
        var folder = await LoadAsync(id, ct);
        var email = request.Email.Trim().ToUpperInvariant();
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.NormalizedEmail == email, ct)
                   ?? throw new NotFoundException(
                       "Bu e-poçtla saytda hesab yoxdur. Müəllim əvvəlcə mimedu.az-da qeydiyyatdan keçməlidir.");

        // Əl ilə giriş də yalnız yoxlanılmış müvafiq fənn müəlliminə verilir.
        var teacher = await _db.LoadFolderTeacherAsync(user.Id, ct);
        var problem = teacher.For(folder.Subject) switch
        {
            FolderEligibility.Ok => null,
            FolderEligibility.Pending => "Bu müəllimin diplomuna hələ baxılmayıb: «Müəllim təsdiqi» bölməsi.",
            FolderEligibility.VideoCallNeeded => "Bu müəllimlə video zəng qeyd olunmayıb: «Müəllim təsdiqi» bölməsi.",
            FolderEligibility.WrongSubject =>
                $"Bu müəllimin təsdiqlənmiş fənni: {string.Join(", ", teacher.Subjects)}. Qovluq isə {folder.Subject} fənnindəndir.",
            _ => "Bu müəllim təsdiqlənməyib. Saytda «Müəllim təsdiqi» bölməsindən diplomunu göndərməlidir."
        };
        if (problem is not null)
        {
            throw new ConflictException(problem);
        }

        var membership = await _db.ExtendFolderAsync(id, user.Id, request.Days, ct);

        // Səbətdə qalsa, müəllim artıq açılmış girişə görə təkrar ödəyə bilərdi.
        _db.CartItems.RemoveRange(await _db.CartItems
            .Where(i => i.ItemType == CatalogItemType.Folder && i.ItemId == id && i.Cart!.UserId == user.Id)
            .ToListAsync(ct));
        _db.AddNotification(
            user.Id, NotificationKinds.Folder, $"«{folder.Name}» sizin üçün açıldı",
            FolderAccess.MemberText(membership), $"/qovluqlar/{id}");
        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Admin qovluğa giriş verdi. Qovluq: {FolderId}, İstifadəçi: {UserId}", id, user.Id);
    }

    public async Task RemoveMemberAsync(Guid id, Guid membershipId, CancellationToken ct)
    {
        var membership = await _db.FolderMemberships
            .FirstOrDefaultAsync(m => m.Id == membershipId && m.FolderId == id, ct)
            ?? throw NotFoundException.For("Üzv", membershipId);
        _db.FolderMemberships.Remove(membership);
        await _db.SaveChangesAsync(ct);
    }

    public async Task ProcessExpirationsAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var soon = now.AddDays(ReminderDays);
        var due = await _db.FolderMemberships
            .Include(m => m.Folder)
            .Include(m => m.User)
            .Where(m => (!m.ExpiryHandled && m.ExpiresAt <= now)
                        || (!m.ReminderSent && m.ExpiresAt > now && m.ExpiresAt <= soon))
            .ToListAsync(ct);

        foreach (var m in due)
        {
            var link = $"/qovluqlar/{m.FolderId}";
            if (m.ExpiresAt > now)
            {
                // Bakı vaxtı (UTC+4).
                var title = $"«{m.Folder!.Name}» girişi tezliklə bitir";
                var text = $"Girişiniz {m.ExpiresAt.AddHours(4):dd.MM.yyyy} tarixində bitir. Davam etmək istəyirsinizsə, "
                           + "yeniləyin: qalan günləriniz itmir.";
                m.ReminderSent = true;
                _db.AddNotification(m.UserId, NotificationKinds.Folder, title, text, link);
                await _db.SaveChangesAsync(ct);
                _emails.EmailUser(m.User!, title, text, link);
                continue;
            }

            m.ReminderSent = true;
            m.ExpiryHandled = true;
            _db.AddNotification(
                m.UserId, NotificationKinds.Folder, $"«{m.Folder!.Name}» girişiniz bitdi",
                "Yeniləsəniz, qovluq yenidən açılacaq.", link);
            await _db.SaveChangesAsync(ct);
            await _emails.NotifyAdminsAsync(
                "Qovluq girişi bitdi",
                $"{m.User!.FullName} ({DriveEmailOf(m)}) — «{m.Folder.Name}». Yeniləməyibsə, WhatsApp qrupundan çıxarın{(m.DriveEmail is null ? "" : ", Drive girişi varsa, onu da bağlayın")}.",
                "/admin/qovluqlar", ct);
        }
    }

    private static string DriveEmailOf(FolderMembership m) => m.DriveEmail ?? m.User?.Email ?? string.Empty;

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static IReadOnlyList<string> Lines(string text) =>
        // Sətrin əvvəlində əl ilə qoyulan "~", "-", "•" işarələri atılır — sayt öz nişanını qoyur.
        text.Split('\n')
            .Select(line => line.Trim().TrimStart('~', '-', '–', '•', '*', ' ').Trim())
            .Where(line => line.Length > 0)
            .ToList();

    private static void Apply(TeacherFolder folder, SaveFolderRequest request)
    {
        folder.Name = request.Name.Trim();
        folder.Subject = request.Subject.Trim();
        folder.Description = request.Description.Trim();
        folder.Contents = string.Join('\n', request.Contents.Select(l => l.Trim()).Where(l => l.Length > 0));
        folder.Price = request.Price;
        folder.DurationDays = request.DurationDays;
        folder.DriveUrl = Clean(request.DriveUrl);
        folder.ContactPhone = PhoneNumbers.Normalize(request.ContactPhone);
        folder.GuideVideoUrl = Clean(request.GuideVideoUrl);
        folder.IsPublished = request.IsPublished;
    }

    private async Task<TeacherFolder> LoadAsync(Guid id, CancellationToken ct) =>
        await _db.TeacherFolders.FirstOrDefaultAsync(f => f.Id == id, ct) ?? throw NotFoundException.For("Qovluq", id);

    private async Task<List<FolderDto>> ToDtosAsync(IReadOnlyCollection<TeacherFolder> folders, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var ids = folders.Select(f => f.Id).ToList();
        var mine = _currentUser.UserId is { } userId
            ? await _db.FolderMemberships
                .AsNoTracking()
                .Include(m => m.User)
                .Where(m => m.UserId == userId && ids.Contains(m.FolderId))
                .ToDictionaryAsync(m => m.FolderId, ct)
            : new Dictionary<Guid, FolderMembership>();
        var teacher = _currentUser.UserId is { } id ? await _db.LoadFolderTeacherAsync(id, ct) : null;
        var rejection = teacher?.Status == TeacherVerificationStatus.Rejected
            ? await _db.TeacherVerifications
                .Where(v => v.UserId == _currentUser.UserId)
                .Select(v => v.RejectionReason)
                .FirstOrDefaultAsync(ct)
            : null;

        return folders.Select(f =>
        {
            var membership = mine.GetValueOrDefault(f.Id);
            var eligibility = teacher?.For(f.Subject);
            var hasAccess = membership is not null && membership.ExpiresAt > now && eligibility == FolderEligibility.Ok;
            return new FolderDto(
                f.Id, f.Name, f.Subject, f.Description, Lines(f.Contents), f.Price, f.DurationDays,
                membership?.ExpiresAt, hasAccess, PosterUrl(f),
                // Qoşulma videosu yalnız yoxlamadan keçmiş müəllimə.
                eligibility == FolderEligibility.Ok ? f.GuideVideoUrl : null,
                // Drive linki müəllimə göndərilmir: oradan endirilən faylda iz olmur.
                null,
                hasAccess ? f.ContactPhone : null,
                hasAccess ? membership!.DriveEmail : null,
                eligibility, rejection, teacher?.Subjects ?? Array.Empty<string>());
        }).ToList();
    }

    private async Task<AdminFolderDto> ToAdminDtoAsync(TeacherFolder f, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        return new AdminFolderDto(
            f.Id, f.Name, f.Subject, f.Description, Lines(f.Contents), f.Price, f.DurationDays, f.DriveUrl, f.ContactPhone, f.GuideVideoUrl,
            PosterUrl(f), f.IsPublished,
            await _db.FolderMemberships.CountAsync(m => m.FolderId == f.Id && m.ExpiresAt > now, ct),
            await _db.CartItems.CountAsync(i => i.ItemType == CatalogItemType.Folder && i.ItemId == f.Id, ct));
    }
}
