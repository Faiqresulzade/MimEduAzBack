using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Mappings;
using MimeduAz.Application.Common.Options;
using MimeduAz.Contracts.Common;
using MimeduAz.Contracts.Resources;
using MimeduAz.Domain.Constants;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

public sealed class ResourceService : IResourceService
{
    private readonly IApplicationDbContext _db;
    private readonly IFileStorageService _files;
    private readonly ICurrentUserService _currentUser;
    private readonly FileStorageOptions _storage;
    private readonly INotificationService _notifications;
    private readonly ILogger<ResourceService> _logger;

    public ResourceService(
        IApplicationDbContext db,
        IFileStorageService files,
        ICurrentUserService currentUser,
        IOptions<FileStorageOptions> storage,
        INotificationService notifications,
        ILogger<ResourceService> logger)
    {
        _db = db;
        _files = files;
        _currentUser = currentUser;
        _storage = storage.Value;
        _notifications = notifications;
        _logger = logger;
    }

    public async Task<PagedResult<ResourceDto>> GetAsync(ResourceQuery query, CancellationToken ct)
    {
        // Status filtri yalnız adminə açıqdır; digərləri həmişə yalnız təsdiqlənmişləri görür.
        var status = _currentUser.IsAdmin ? query.Status ?? ResourceStatus.Approved : ResourceStatus.Approved;

        var q = _db.Resources
            .AsNoTracking()
            .Include(r => r.Author)
            .Include(r => r.Quiz)
            .Where(r => r.Status == status);

        if (_currentUser.IsPupil)
        {
            q = q.Where(r => r.VisibleToStudents && !r.IsPaid
                && (r.Type == ResourceType.Video || r.Type == ResourceType.ExternalLink));
        }

        if (!string.IsNullOrWhiteSpace(query.Subject))
        {
            var subject = query.Subject.Trim();
            q = q.Where(r => r.Subject == subject);
        }

        if (query.Grade is > 0)
        {
            q = q.Where(r => r.Grade == query.Grade);
        }

        if (query.Type is not null)
        {
            q = q.Where(r => r.Type == query.Type);
        }

        if (query.IsPaid is not null)
        {
            q = q.Where(r => r.IsPaid == query.IsPaid);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            // Provayderdən asılı olmasın deyə ToLower/Contains istifadə olunur.
            var term = query.Search.Trim().ToLower();
            q = q.Where(r => r.Name.ToLower().Contains(term));
        }

        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var total = await q.CountAsync(ct);
        var items = await q
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<ResourceDto>
        {
            Items = await MapManyAsync(items, ct),
            Page = page,
            PageSize = pageSize,
            TotalCount = total
        };
    }

    public async Task<ResourceDetailDto> GetByIdAsync(Guid id, CancellationToken ct)
    {
        var resource = await _db.Resources
            .AsNoTracking()
            .Include(r => r.Author)
            .Include(r => r.Quiz)
            .FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw NotFoundException.For("Resurs", id);

        await EnsurePupilCanOpenAsync(resource, ct);

        // Təsdiqlənməmiş resursu yalnız müəllifi və admin görə bilər.
        if (resource.Status != ResourceStatus.Approved
            && !_currentUser.IsAdmin
            && resource.AuthorId != _currentUser.UserId)
        {
            // Silinmiş (Removed) resursu əvvəl almış istifadəçi görməyə davam edir.
            if (resource.Status != ResourceStatus.Removed
                || !(await GetPurchasedIdsAsync(new[] { resource.Id }, ct)).Contains(resource.Id))
            {
                throw NotFoundException.For("Resurs", id);
            }
        }

        return resource.ToDetailDto(await BuildViewAsync(resource, ct));
    }

    public async Task<ResourceDetailDto> CreateAsync(
        CreateResourceRequest request,
        ResourceFileUpload file,
        CancellationToken ct)
    {
        var authorId = _currentUser.RequireUserId();

        if (request.IsPaid)
        {
            await _db.EnsureCanSellAsync(_currentUser, ct);
        }

        ValidateFile(file);

        var storedPath = await _files.SaveAsync(file.Content, file.FileName, ct);

        var resource = new Resource
        {
            Name = request.Name.Trim(),
            Subject = request.Subject.Trim(),
            Grade = request.Grade,
            Type = request.Type,
            AuthorId = authorId,
            IsPaid = request.IsPaid,
            // Pulsuz resursda qiymət həmişə sıfırdır, göndərilən dəyərdən asılı olmayaraq.
            Price = request.IsPaid ? request.Price : 0m,
            Status = ResourceStatus.Pending,
            FilePath = storedPath,
            OriginalFileName = Path.GetFileName(file.FileName),
            CreatedAt = DateTime.UtcNow
        };

        _db.Resources.Add(resource);
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Yeni resurs yükləndi və moderasiyaya göndərildi. ResourceId: {ResourceId}", resource.Id);

        resource.Author = await _db.Users.FirstOrDefaultAsync(u => u.Id == authorId, ct);
        await _notifications.NotifyAdminsOfPendingResourceAsync(resource, ct);

        return resource.ToDetailDto(AuthorView);
    }

    public async Task<ResourceDetailDto> CreateLinkAsync(CreateResourceLinkRequest request, CancellationToken ct)
    {
        var authorId = _currentUser.RequireUserId();

        if (request.Type is not (ResourceType.Video or ResourceType.ExternalLink))
        {
            throw new ValidationFailedException(
                "type", "Bu endpoint yalnız Video və ExternalLink tipləri üçündür; fayl əsaslı resurslar multipart ilə göndərilir.");
        }

        // Xarici linki ödənişli satmaq mənasızdır - link bir dəfə paylaşıldıqdan
        // sonra ona nəzarət etmək mümkün deyil.
        if (request.IsPaid)
        {
            throw new ValidationFailedException(
                "isPaid", "Video və xarici linklər yalnız pulsuz paylaşılır. Ödənişli satış üçün fayl yükləyin.");
        }

        var resource = new Resource
        {
            Name = request.Name.Trim(),
            Subject = request.Subject.Trim(),
            Grade = request.Grade,
            Type = request.Type,
            AuthorId = authorId,
            IsPaid = false,
            Price = 0m,
            // Seçim göndərilməyibsə: oyun və xarici link şagirdlərə açıq, video yalnız müəllimlərə.
            VisibleToStudents = request.VisibleToStudents ?? request.Type == ResourceType.ExternalLink,
            Status = ResourceStatus.Pending,
            ExternalUrl = request.ExternalUrl.Trim(),
            CreatedAt = DateTime.UtcNow
        };

        _db.Resources.Add(resource);
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Link əsaslı resurs yükləndi və moderasiyaya göndərildi. ResourceId: {ResourceId}, Tip: {Type}",
            resource.Id, resource.Type);

        resource.Author = await _db.Users.FirstOrDefaultAsync(u => u.Id == authorId, ct);
        await _notifications.NotifyAdminsOfPendingResourceAsync(resource, ct);

        return resource.ToDetailDto(AuthorView);
    }

    public async Task<ResourceDetailDto> SetStudentVisibilityAsync(Guid id, bool visible, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();

        var resource = await _db.Resources
            .Include(r => r.Author)
            .Include(r => r.Quiz)
            .FirstOrDefaultAsync(r => r.Id == id && r.Status != ResourceStatus.Removed, ct)
            ?? throw NotFoundException.For("Resurs", id);

        if (resource.AuthorId != userId && !_currentUser.IsAdmin)
        {
            throw new ForbiddenException("Yalnız öz resursunuzu dəyişə bilərsiniz.");
        }

        if (visible && (!resource.IsLinkBased || resource.IsPaid))
        {
            throw new BadRequestException("Şagirdlərə yalnız pulsuz video və xarici linklər açıla bilər.");
        }

        resource.VisibleToStudents = visible;
        await _db.SaveChangesAsync(ct);

        return resource.ToDetailDto(await BuildViewAsync(resource, ct));
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();

        var resource = await _db.Resources
            .FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw NotFoundException.For("Resurs", id);

        if (resource.AuthorId != userId && !_currentUser.IsAdmin)
        {
            throw new ForbiddenException("Yalnız öz resursunuzu silə bilərsiniz.");
        }

        if (resource.Status == ResourceStatus.Removed)
        {
            throw NotFoundException.For("Resurs", id);
        }

        // Silinən resurs kiminsə səbətində qalarsa ödəniş mərhələsində xəta verərdi.
        var staleCartItems = await _db.CartItems
            .Where(i => i.ItemType == CatalogItemType.Resource && i.ItemId == id)
            .ToListAsync(ct);
        _db.CartItems.RemoveRange(staleCartItems);

        // Sifarişi olan resurs alıcıda və qazanc hesabatında qalmalıdır; imtahan nəticəsi olanda isə
        // kaskad silmə verilmiş sertifikatları da aparardı. Hər iki halda yalnız kataloqdan çıxarılır.
        var mustKeep =
            await _db.OrderItems.AnyAsync(oi => oi.ItemType == CatalogItemType.Resource && oi.ItemId == id, ct)
            || await _db.QuizAttempts.AnyAsync(a => a.Quiz!.ResourceId == id, ct);

        if (mustKeep)
        {
            resource.Status = ResourceStatus.Removed;
        }
        else
        {
            _db.Resources.Remove(resource);
        }

        if (resource.AuthorId != userId)
        {
            var fileLost = !resource.IsLinkBased && !await _files.ExistsAsync(resource.FilePath, ct);
            _db.AddNotification(
                resource.AuthorId, NotificationKinds.Removed, "Materialınız Resurs Bankından çıxarıldı",
                fileLost
                    ? $"«{resource.Name}» — texniki səbəbdən faylı itmişdi. Zəhmət olmasa, yenidən yükləyin."
                    : $"«{resource.Name}» administrator tərəfindən silindi. Sualınız varsa, bizə yazın.",
                fileLost ? "/panel/yukle" : null);
        }

        await _db.SaveChangesAsync(ct);

        if (!mustKeep && !string.IsNullOrWhiteSpace(resource.FilePath))
        {
            try
            {
                await _files.DeleteAsync(resource.FilePath, ct);
            }
            catch (Exception ex)
            {
                // Qeyd artıq silinib — qalan fayl istifadəçiyə xəta göstərməyə səbəb deyil.
                _logger.LogWarning(ex, "Resurs faylı silinmədi: {Path}", resource.FilePath);
            }
        }

        _logger.LogInformation(
            "Resurs silindi. ResourceId: {ResourceId}, Silən: {UserId}, Kataloqdan çıxarılıb: {Kept}",
            id, userId, mustKeep);
    }

    public async Task<ResourceDownloadDto> DownloadAsync(Guid id, CancellationToken ct)
    {
        var resource = await _db.Resources
            .FirstOrDefaultAsync(r => r.Id == id, ct)
            ?? throw NotFoundException.For("Resurs", id);

        await EnsurePupilCanOpenAsync(resource, ct);

        var isOwner = _currentUser.UserId is not null && resource.AuthorId == _currentUser.UserId;

        // Removed: pulsuz resurs heç kimə, ödənişli resurs isə yalnız alana açılır (aşağıdakı satınalma yoxlaması).
        var removedButSold = resource.Status == ResourceStatus.Removed && resource.IsPaid;

        if (resource.Status != ResourceStatus.Approved && !removedButSold && !isOwner && !_currentUser.IsAdmin)
        {
            throw NotFoundException.For("Resurs", id);
        }

        if (resource.IsPaid && !isOwner && !_currentUser.IsAdmin)
        {
            var userId = _currentUser.UserId
                ?? throw new UnauthorizedException("Ödənişli resursu endirmək üçün daxil olun.");

            var purchased = await _db.OrderItems
                .AnyAsync(oi =>
                    oi.ItemType == CatalogItemType.Resource &&
                    oi.ItemId == resource.Id &&
                    oi.Order!.UserId == userId &&
                    oi.Order.Status == OrderStatus.Paid, ct);

            if (!purchased)
            {
                throw new ForbiddenException("Bu resursu endirmək üçün əvvəlcə satın almalısınız.");
            }
        }

        // Link əsaslı resursda fayl yoxdur - xarici ünvan qaytarılır.
        if (resource.IsLinkBased)
        {
            if (string.IsNullOrWhiteSpace(resource.ExternalUrl))
            {
                throw new NotFoundException("Bu resursun linki mövcud deyil.");
            }

            resource.Downloads += 1;
            await _db.SaveChangesAsync(ct);

            return new ResourceDownloadDto(
                resource.Id,
                resource.Name,
                resource.ExternalUrl,
                IsExternal: true,
                resource.Downloads);
        }

        if (string.IsNullOrWhiteSpace(resource.FilePath))
        {
            throw new NotFoundException("Bu resursun faylı mövcud deyil.");
        }

        if (!await _files.ExistsAsync(resource.FilePath, ct))
        {
            throw new NotFoundException("Bu materialın faylı serverdə tapılmadı. Müəllif yenidən yükləyəndə açılacaq.");
        }

        resource.Downloads += 1;
        await _db.SaveChangesAsync(ct);

        return new ResourceDownloadDto(
            resource.Id,
            resource.OriginalFileName ?? Path.GetFileName(resource.FilePath),
            _files.GetPublicUrl(resource.FilePath),
            IsExternal: false,
            resource.Downloads);
    }

    public async Task<IReadOnlyList<ResourceDto>> GetMineAsync(CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();

        var resources = await _db.Resources
            .AsNoTracking()
            .Include(r => r.Author)
            .Include(r => r.Quiz)
            .Where(r => r.AuthorId == userId && r.Status != ResourceStatus.Removed)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(ct);

        return await MapManyAsync(resources, ct);
    }

    public async Task<IReadOnlyList<ResourceDto>> GetPurchasedAsync(CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();

        var purchasedIds = await _db.OrderItems
            .AsNoTracking()
            .Where(oi =>
                oi.ItemType == CatalogItemType.Resource &&
                oi.Order!.UserId == userId &&
                oi.Order.Status == OrderStatus.Paid)
            .Select(oi => oi.ItemId)
            .Distinct()
            .ToListAsync(ct);

        if (purchasedIds.Count == 0)
        {
            return Array.Empty<ResourceDto>();
        }

        var resources = await _db.Resources
            .AsNoTracking()
            .Include(r => r.Author)
            .Include(r => r.Quiz)
            .Where(r => purchasedIds.Contains(r.Id))
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(ct);

        var purchased = purchasedIds.ToHashSet();
        return resources.Select(r => r.ToDto(BuildView(r, purchased))).ToList();
    }

    public async Task<AuthorProfileDto> GetAuthorProfileAsync(Guid authorId, CancellationToken ct)
    {
        var author = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == authorId, ct)
            ?? throw NotFoundException.For("Müəllif", authorId);

        // İctimai profildə yalnız təsdiqlənmiş resurslar görünür.
        var resources = await _db.Resources
            .AsNoTracking()
            .Include(r => r.Author)
            .Include(r => r.Quiz)
            .Where(r => r.AuthorId == authorId && r.Status == ResourceStatus.Approved)
            .OrderByDescending(r => r.Downloads)
            .ToListAsync(ct);

        if (_currentUser.IsPupil)
        {
            resources = resources.Where(r => r.IsOpenToPupils()).ToList();
        }

        return new AuthorProfileDto(
            author.Id,
            author.FullName,
            author.Subject,
            resources.Count,
            resources.Sum(r => r.Downloads),
            await MapManyAsync(resources, ct),
            author.TeacherVerifiedAt is not null);
    }

    /// <summary>Şagirdə yalnız açıq linklər; hesabı dəyişməzdən əvvəl aldığı material onda qalır.</summary>
    private async Task EnsurePupilCanOpenAsync(Resource resource, CancellationToken ct)
    {
        if (!_currentUser.IsPupil || resource.IsOpenToPupils()) return;
        if (!(await GetPurchasedIdsAsync(new[] { resource.Id }, ct)).Contains(resource.Id)) _currentUser.EnsureNotPupil();
    }

    /// <summary>Yeni yaradılan resurs həmişə müəllifin öz gözü ilə qaytarılır.</summary>
    private ResourceViewContext AuthorView => new(IsPurchased: false, IsAuthor: true, _currentUser.IsAdmin);

    /// <summary>
    /// Verilmiş resurslardan cari istifadəçinin ödənişini tamamladıqlarını qaytarır.
    /// Anonim istifadəçi üçün sorğu ümumiyyətlə göndərilmir.
    /// </summary>
    private async Task<HashSet<Guid>> GetPurchasedIdsAsync(
        IReadOnlyCollection<Guid> resourceIds,
        CancellationToken ct)
    {
        var userId = _currentUser.UserId;

        if (userId is null || resourceIds.Count == 0)
        {
            return new HashSet<Guid>();
        }

        var ids = await _db.OrderItems
            .AsNoTracking()
            .Where(oi =>
                oi.ItemType == CatalogItemType.Resource &&
                resourceIds.Contains(oi.ItemId) &&
                oi.Order!.UserId == userId &&
                oi.Order.Status == OrderStatus.Paid)
            .Select(oi => oi.ItemId)
            .Distinct()
            .ToListAsync(ct);

        return ids.ToHashSet();
    }

    private ResourceViewContext BuildView(Resource resource, IReadOnlySet<Guid> purchasedIds) =>
        new(purchasedIds.Contains(resource.Id),
            _currentUser.UserId is not null && resource.AuthorId == _currentUser.UserId,
            _currentUser.IsAdmin);

    private async Task<ResourceViewContext> BuildViewAsync(Resource resource, CancellationToken ct)
    {
        // Ödənişli resurslarda sorğu lazımdır; pulsuzda cavab onsuz da dəyişmir.
        if (!resource.IsPaid)
        {
            return BuildView(resource, new HashSet<Guid>());
        }

        var purchased = await GetPurchasedIdsAsync(new[] { resource.Id }, ct);
        return BuildView(resource, purchased);
    }

    private async Task<List<ResourceDto>> MapManyAsync(
        IReadOnlyList<Resource> resources,
        CancellationToken ct)
    {
        // Səhifədəki bütün ödənişli resurslar üçün tək sorğu - N+1 olmasın deyə.
        var paidIds = resources.Where(r => r.IsPaid).Select(r => r.Id).ToList();
        var purchased = await GetPurchasedIdsAsync(paidIds, ct);

        return resources.Select(r => r.ToDto(BuildView(r, purchased))).ToList();
    }

    private void ValidateFile(ResourceFileUpload file)
    {
        if (file.Length <= 0)
        {
            throw new ValidationFailedException("file", "Fayl boşdur.");
        }

        if (file.Length > _storage.MaxFileSizeBytes)
        {
            var limitMb = _storage.MaxFileSizeBytes / (1024 * 1024);
            throw new ValidationFailedException("file", $"Faylın ölçüsü {limitMb} MB-dan çox ola bilməz.");
        }

        var extension = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(extension)
            || !_storage.AllowedExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            var allowed = string.Join(", ", _storage.AllowedExtensions);
            throw new ValidationFailedException("file", $"Yalnız bu formatlar qəbul olunur: {allowed}.");
        }
    }
}
