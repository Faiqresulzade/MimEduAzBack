using Microsoft.EntityFrameworkCore;
using MimeduAz.Application.Common;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Contracts.Carts;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

public sealed class CartService : ICartService
{
    private const int MaxBookQuantity = 20;

    private readonly IApplicationDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IFileStorageService _files;

    public CartService(IApplicationDbContext db, ICurrentUserService currentUser, IFileStorageService files)
    {
        _db = db;
        _currentUser = currentUser;
        _files = files;
    }

    public async Task<CartDto> GetAsync(CancellationToken ct)
    {
        var cart = await GetOrCreateCartAsync(_currentUser.RequireUserId(), ct);
        return await ToDtoAsync(cart, ct);
    }

    public async Task<CartDto> AddItemAsync(AddCartItemRequest request, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();

        // Şagird yalnız sınaq ala bilər.
        if (request.ItemType != CatalogItemType.Exam) _currentUser.EnsureNotPupil();

        var cart = await GetOrCreateCartAsync(userId, ct);

        var price = request.ItemType switch
        {
            CatalogItemType.Resource => await ResolveResourcePriceAsync(request.ItemId, userId, ct),
            CatalogItemType.Training => await ResolveTrainingPriceAsync(request.ItemId, userId, ct),
            CatalogItemType.Exam => await ResolveExamPriceAsync(request.ItemId, userId, ct),
            CatalogItemType.Folder => await ResolveFolderPriceAsync(request.ItemId, userId, ct),
            CatalogItemType.Book => await ResolveBookPriceAsync(request.ItemId, ct),
            _ => throw new BadRequestException("Naməlum məhsul növü.")
        };

        if (cart.Items.Any(i => i.ItemType == request.ItemType && i.ItemId == request.ItemId))
        {
            throw new ConflictException("Bu məhsul artıq səbətdədir.");
        }

        var item = new CartItem
        {
            CartId = cart.Id,
            ItemType = request.ItemType,
            ItemId = request.ItemId,
            Price = price,
            AddedAt = DateTime.UtcNow
        };

        // Açıq şəkildə DbSet-ə əlavə edirik: Id əvvəlcədən doldurulduğu üçün
        // yalnız naviqasiya kolleksiyasına atsaq EF onu "Modified" kimi izləyər.
        // cart.Items relationship fixup ilə avtomatik yenilənir.
        _db.CartItems.Add(item);

        await _db.SaveChangesAsync(ct);
        return await ToDtoAsync(cart, ct);
    }

    public async Task<CartDto> SetQuantityAsync(Guid cartItemId, int quantity, CancellationToken ct)
    {
        if (quantity is < 1 or > MaxBookQuantity)
        {
            throw new BadRequestException($"Say 1 ilə {MaxBookQuantity} arasında olmalıdır.");
        }

        var cart = await GetOrCreateCartAsync(_currentUser.RequireUserId(), ct);
        var item = cart.Items.FirstOrDefault(i => i.Id == cartItemId)
                   ?? throw NotFoundException.For("Səbət sətri", cartItemId);

        if (item.ItemType != CatalogItemType.Book)
        {
            throw new BadRequestException("Yalnız kitabın sayını dəyişmək olar.");
        }

        item.Quantity = quantity;
        await _db.SaveChangesAsync(ct);
        return await ToDtoAsync(cart, ct);
    }

    public async Task<CartDto> RemoveItemAsync(Guid cartItemId, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var cart = await GetOrCreateCartAsync(userId, ct);

        var item = cart.Items.FirstOrDefault(i => i.Id == cartItemId)
                   ?? throw NotFoundException.For("Səbət sətri", cartItemId);

        _db.CartItems.Remove(item);
        cart.Items.Remove(item);
        await _db.SaveChangesAsync(ct);

        return await ToDtoAsync(cart, ct);
    }

    private async Task<Cart> GetOrCreateCartAsync(Guid userId, CancellationToken ct)
    {
        var cart = await _db.Carts
            .Include(c => c.Items)
            .FirstOrDefaultAsync(c => c.UserId == userId, ct);

        if (cart is not null)
        {
            return cart;
        }

        cart = new Cart { UserId = userId, CreatedAt = DateTime.UtcNow };
        _db.Carts.Add(cart);
        await _db.SaveChangesAsync(ct);
        return cart;
    }

    private async Task<decimal> ResolveResourcePriceAsync(Guid resourceId, Guid userId, CancellationToken ct)
    {
        var resource = await _db.Resources
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == resourceId, ct)
            ?? throw NotFoundException.For("Resurs", resourceId);

        if (resource.Status != ResourceStatus.Approved)
        {
            throw new BadRequestException("Bu resurs hələ təsdiqlənməyib.");
        }

        if (!resource.IsPaid)
        {
            throw new BadRequestException("Pulsuz resursu birbaşa endirə bilərsiniz, səbətə əlavə etməyə ehtiyac yoxdur.");
        }

        if (resource.AuthorId == userId)
        {
            throw new BadRequestException("Öz resursunuzu satın ala bilməzsiniz.");
        }

        var alreadyBought = await _db.OrderItems.AnyAsync(oi =>
            oi.ItemType == CatalogItemType.Resource &&
            oi.ItemId == resourceId &&
            oi.Order!.UserId == userId &&
            oi.Order.Status == OrderStatus.Paid, ct);

        if (alreadyBought)
        {
            throw new ConflictException("Bu resursu artıq almısınız.");
        }

        // Faylı itmiş material satılmamalıdır — alıcı ödəyib heç nə açmazdı.
        if (!resource.IsLinkBased && !await _files.ExistsAsync(resource.FilePath, ct))
        {
            throw new BadRequestException("Bu materialın faylı hazırda əlçatan deyil, ona görə satışda deyil.");
        }

        return resource.Price;
    }

    private async Task<decimal> ResolveTrainingPriceAsync(Guid trainingId, Guid userId, CancellationToken ct)
    {
        var training = await _db.Trainings
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == trainingId, ct)
            ?? throw NotFoundException.For("Təlim", trainingId);

        if (training.IsArchived)
        {
            throw new ConflictException("Bu təlim artıq keçirilib və satışda deyil.");
        }

        var alreadyEnrolled = await _db.Enrollments
            .AnyAsync(e => e.TrainingId == trainingId && e.UserId == userId, ct);

        if (alreadyEnrolled)
        {
            throw new ConflictException("Bu təlimə artıq yazılmısınız.");
        }

        if (training.SeatLimit is not null)
        {
            var seatsTaken = await _db.Enrollments.CountAsync(e => e.TrainingId == trainingId, ct);
            if (seatsTaken >= training.SeatLimit.Value)
            {
                throw new ConflictException("Bu təlimdə boş yer qalmayıb.");
            }
        }

        return training.Price;
    }

    private async Task<decimal> ResolveExamPriceAsync(Guid examId, Guid userId, CancellationToken ct)
    {
        var exam = await _db.Exams
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == examId, ct)
            ?? throw NotFoundException.For("Sınaq", examId);

        if (exam.Status != ExamStatus.Approved)
        {
            throw new BadRequestException("Bu sınaq hələ təsdiqlənməyib.");
        }

        if (!exam.IsPaid)
        {
            throw new BadRequestException("Pulsuz sınağa birbaşa başlaya bilərsiniz, səbətə əlavə etməyə ehtiyac yoxdur.");
        }

        await _db.EnsureExamOnSaleAsync(exam, ct);

        if (exam.AuthorId == userId)
        {
            throw new BadRequestException("Öz sınağınızı satın ala bilməzsiniz.");
        }

        var alreadyBought = await _db.OrderItems.AnyAsync(oi =>
            oi.ItemType == CatalogItemType.Exam &&
            oi.ItemId == examId &&
            oi.Order!.UserId == userId &&
            oi.Order.Status == OrderStatus.Paid, ct);

        if (alreadyBought)
        {
            throw new ConflictException("Bu sınağı artıq almısınız.");
        }

        return exam.Price;
    }

    /// <summary>Aktiv girişi olan da ala bilər — müddət uzanır.</summary>
    private async Task<decimal> ResolveFolderPriceAsync(Guid folderId, Guid userId, CancellationToken ct)
    {
        var folder = await _db.TeacherFolders
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == folderId && f.IsPublished, ct)
            ?? throw NotFoundException.For("Qovluq", folderId);

        await _db.EnsureFolderTeacherAsync(userId, folder.Subject, ct);

        // Drive girişi və qrup üçün müəllimlə əlaqə saxlanılır.
        if (!await _db.Users.AnyAsync(u => u.Id == userId && u.PhoneNumber != null && u.PhoneNumber != "", ct))
        {
            throw new BadRequestException("Qovluğa qoşulmaq üçün əlaqə nömrənizi yazın.");
        }

        return folder.Price;
    }

    private async Task<decimal> ResolveBookPriceAsync(Guid bookId, CancellationToken ct) =>
        await _db.Books
            .Where(b => b.Id == bookId && b.IsPublished)
            .Select(b => (decimal?)b.Price)
            .FirstOrDefaultAsync(ct)
        ?? throw NotFoundException.For("Kitab", bookId);

    private async Task<CartDto> ToDtoAsync(Cart cart, CancellationToken ct)
    {
        var items = cart.Items.OrderBy(i => i.AddedAt).ToList();

        var resourceIds = items.Where(i => i.ItemType == CatalogItemType.Resource).Select(i => i.ItemId).ToList();
        var trainingIds = items.Where(i => i.ItemType == CatalogItemType.Training).Select(i => i.ItemId).ToList();
        var examIds = items.Where(i => i.ItemType == CatalogItemType.Exam).Select(i => i.ItemId).ToList();

        var resourceNames = await _db.Resources
            .AsNoTracking()
            .Where(r => resourceIds.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, r => r.Name, ct);

        var trainingNames = await _db.Trainings
            .AsNoTracking()
            .Where(t => trainingIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, t => t.Name, ct);

        var examNames = await _db.Exams
            .AsNoTracking()
            .Where(e => examIds.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id, e => e.Name, ct);

        var folderIds = items.Where(i => i.ItemType == CatalogItemType.Folder).Select(i => i.ItemId).ToList();
        var folderNames = await _db.TeacherFolders
            .AsNoTracking()
            .Where(f => folderIds.Contains(f.Id))
            .ToDictionaryAsync(f => f.Id, f => $"{f.Name} — {f.DurationDays} günlük giriş", ct);

        var bookIds = items.Where(i => i.ItemType == CatalogItemType.Book).Select(i => i.ItemId).ToList();
        var books = await _db.Books
            .AsNoTracking()
            .Where(b => bookIds.Contains(b.Id))
            .ToDictionaryAsync(b => b.Id, ct);

        var dtos = items.Select(i => new CartItemDto(
            i.Id,
            i.ItemType,
            i.ItemId,
            i.ItemType switch
            {
                CatalogItemType.Resource => resourceNames.GetValueOrDefault(i.ItemId, "Silinmiş resurs"),
                CatalogItemType.Exam => examNames.GetValueOrDefault(i.ItemId, "Silinmiş sınaq"),
                CatalogItemType.Folder => folderNames.GetValueOrDefault(i.ItemId, "Silinmiş qovluq"),
                CatalogItemType.Book => books.GetValueOrDefault(i.ItemId)?.Title ?? "Silinmiş kitab",
                _ => trainingNames.GetValueOrDefault(i.ItemId, "Silinmiş təlim")
            },
            i.Price * i.Quantity,
            i.AddedAt,
            i.Quantity)).ToList();

        var delivery = BookDelivery.Total(items
            .Where(i => books.ContainsKey(i.ItemId))
            .Select(i => (books[i.ItemId], i.Quantity)));

        return new CartDto(cart.Id, dtos, dtos.Sum(d => d.Price) + delivery, delivery);
    }
}
