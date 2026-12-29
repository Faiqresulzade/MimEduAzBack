using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Mappings;
using MimeduAz.Application.Common.Options;
using MimeduAz.Contracts.Books;
using MimeduAz.Domain.Constants;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

public interface IBookService
{
    Task<IReadOnlyList<BookDto>> GetPublishedAsync(CancellationToken ct);
    Task<BookDto> GetByIdAsync(Guid id, CancellationToken ct);

    Task<IReadOnlyList<BookDto>> GetAllAsync(CancellationToken ct);
    Task<BookDto> CreateAsync(SaveBookRequest request, CancellationToken ct);
    Task<BookDto> UpdateAsync(Guid id, SaveBookRequest request, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
    Task<BookDto> SetCoverAsync(Guid id, BookCoverUpload cover, CancellationToken ct);
    Task<BookDto> RemoveCoverAsync(Guid id, CancellationToken ct);

    /// <summary>Ödənilmiş kitab sifarişləri: əvvəl göndərilməyənlər (köhnədən yeniyə), sonra göndərilənlər.</summary>
    Task<IReadOnlyList<BookOrderDto>> GetOrdersAsync(CancellationToken ct);

    /// <summary>Sifarişi göndərilmiş edir və alıcıya bildiriş yazır.</summary>
    Task<BookOrderDto> MarkShippedAsync(Guid orderId, ShipBookOrderRequest request, CancellationToken ct);

    /// <summary>Səhvən vurulan «Göndərildi»ni geri alır.</summary>
    Task<BookOrderDto> UndoShippedAsync(Guid orderId, CancellationToken ct);
}

/// <summary>Bir bağlamanın çatdırılma haqqı.</summary>
public static class BookDelivery
{
    /// <summary>
    /// Tək göndərmə haqqı ən böyük olan bir nüsxə tam, bağlamadakı qalan nüsxələr birgə göndərmə haqqı ilə hesablanır.
    /// </summary>
    public static decimal Total(IEnumerable<(Book Book, int Quantity)> lines)
    {
        var list = lines.Where(l => l.Quantity > 0).ToList();
        if (list.Count == 0) return 0m;

        var first = list.OrderByDescending(l => l.Book.DeliveryFee).ThenBy(l => l.Book.ExtraDeliveryFee).First().Book;
        return first.DeliveryFee - first.ExtraDeliveryFee + list.Sum(l => l.Book.ExtraDeliveryFee * l.Quantity);
    }
}

public sealed class BookService : IBookService
{
    private const string CoverFolder = "uploads/books";

    private readonly IApplicationDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly INotificationService _emails;
    private readonly IFileStorageService _files;
    private readonly IPosterImageProcessor _images;
    private readonly FileStorageOptions _storage;
    private readonly ILogger<BookService> _logger;

    public BookService(
        IApplicationDbContext db,
        ICurrentUserService currentUser,
        INotificationService emails,
        IFileStorageService files,
        IPosterImageProcessor images,
        IOptions<FileStorageOptions> storage,
        ILogger<BookService> logger)
    {
        _db = db;
        _currentUser = currentUser;
        _emails = emails;
        _files = files;
        _images = images;
        _storage = storage.Value;
        _logger = logger;
    }

    public async Task<IReadOnlyList<BookDto>> GetPublishedAsync(CancellationToken ct)
    {
        if (_currentUser.IsPupil) return Array.Empty<BookDto>();

        var books = await _db.Books.AsNoTracking().Where(b => b.IsPublished).OrderBy(b => b.CreatedAt).ToListAsync(ct);
        return books.Select(ToDto).ToList();
    }

    public async Task<BookDto> GetByIdAsync(Guid id, CancellationToken ct)
    {
        _currentUser.EnsureNotPupil();
        var book = await _db.Books.AsNoTracking().FirstOrDefaultAsync(b => b.Id == id, ct);
        if (book is null || (!book.IsPublished && !_currentUser.IsAdmin)) throw NotFoundException.For("Kitab", id);
        return ToDto(book);
    }

    public async Task<IReadOnlyList<BookDto>> GetAllAsync(CancellationToken ct)
    {
        var books = await _db.Books.AsNoTracking().OrderBy(b => b.CreatedAt).ToListAsync(ct);
        return books.Select(ToDto).ToList();
    }

    public async Task<BookDto> CreateAsync(SaveBookRequest request, CancellationToken ct)
    {
        var book = new Book();
        Apply(book, request);
        _db.Books.Add(book);
        await _db.SaveChangesAsync(ct);
        return ToDto(book);
    }

    public async Task<BookDto> UpdateAsync(Guid id, SaveBookRequest request, CancellationToken ct)
    {
        var book = await LoadAsync(id, ct);
        var priceChanged = book.Price != request.Price;
        Apply(book, request);

        if (priceChanged)
        {
            // Səbətdə gözləyənlər köhnə qiymətlə ödəməsin.
            var waiting = await _db.CartItems
                .Where(i => i.ItemType == CatalogItemType.Book && i.ItemId == id)
                .ToListAsync(ct);
            foreach (var item in waiting)
            {
                item.Price = book.Price;
            }
        }

        await _db.SaveChangesAsync(ct);
        return ToDto(book);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var book = await LoadAsync(id, ct);
        if (await _db.OrderItems.AnyAsync(i => i.ItemType == CatalogItemType.Book && i.ItemId == id, ct))
        {
            throw new ConflictException("Bu kitabın sifarişi var, silinmir. «Saytda göstər»i söndürün.");
        }

        _db.CartItems.RemoveRange(await _db.CartItems
            .Where(i => i.ItemType == CatalogItemType.Book && i.ItemId == id)
            .ToListAsync(ct));
        _db.Books.Remove(book);
        await _db.SaveChangesAsync(ct);
        await DeleteFileQuietlyAsync(book.CoverPath, ct);
    }

    public async Task<BookDto> SetCoverAsync(Guid id, BookCoverUpload cover, CancellationToken ct)
    {
        if (cover.Length <= 0 || cover.Length > _storage.MaxImageSizeBytes)
        {
            throw new ValidationFailedException(
                "file", $"Şəklin ölçüsü {_storage.MaxImageSizeBytes / (1024 * 1024)} MB-dan çox ola bilməz.");
        }

        if (!_storage.AllowedImageExtensions.Contains(Path.GetExtension(cover.FileName), StringComparer.OrdinalIgnoreCase))
        {
            throw new ValidationFailedException(
                "file", $"Yalnız bu formatlar qəbul olunur: {string.Join(", ", _storage.AllowedImageExtensions)}.");
        }

        var book = await LoadAsync(id, ct);
        var oldPath = book.CoverPath;
        using (var compressed = await _images.CompressAsync(cover.Content, ct))
        {
            // Sıxılmasa (oxunmayan şəkil) orijinal saxlanılır.
            if (compressed is null) cover.Content.Position = 0;
            book.CoverPath = compressed is null
                ? await _files.SaveAsync(cover.Content, cover.FileName, ct, CoverFolder)
                : await _files.SaveAsync(compressed, Path.GetFileNameWithoutExtension(cover.FileName) + ".webp", ct, CoverFolder);
        }

        await _db.SaveChangesAsync(ct);
        await DeleteFileQuietlyAsync(oldPath, ct);
        return ToDto(book);
    }

    public async Task<BookDto> RemoveCoverAsync(Guid id, CancellationToken ct)
    {
        var book = await LoadAsync(id, ct);
        var oldPath = book.CoverPath;
        book.CoverPath = null;
        await _db.SaveChangesAsync(ct);
        await DeleteFileQuietlyAsync(oldPath, ct);
        return ToDto(book);
    }

    public async Task<IReadOnlyList<BookOrderDto>> GetOrdersAsync(CancellationToken ct)
    {
        var orders = await _db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Where(o => o.Status == OrderStatus.Paid && o.Items.Any(i => i.ItemType == CatalogItemType.Book))
            .ToListAsync(ct);

        return orders.Where(o => o.ShippedAt is null).OrderBy(o => o.PaidAt)
            .Concat(orders.Where(o => o.ShippedAt is not null).OrderByDescending(o => o.ShippedAt))
            .Select(ToOrderDto)
            .ToList();
    }

    public async Task<BookOrderDto> MarkShippedAsync(Guid orderId, ShipBookOrderRequest request, CancellationToken ct)
    {
        var order = await LoadOrderAsync(orderId, ct);
        var first = order.ShippedAt is null;
        order.ShippedAt ??= DateTime.UtcNow;
        order.TrackingCode = string.IsNullOrWhiteSpace(request.TrackingCode) ? null : request.TrackingCode.Trim();

        const string title = "Kitab sifarişiniz poçta verildi";
        var text = $"Sifariş {order.Code} göndərildi."
                   + (order.TrackingCode is null ? string.Empty : $" İzləmə kodu: {order.TrackingCode}.");
        // Alıcı hesabını silibsə, ünvan yalnız göndərilənə qədər saxlanılırdı.
        var deleted = order.User?.Email?.EndsWith("@deleted.mimedu.az", StringComparison.OrdinalIgnoreCase) ?? false;
        if (deleted) order.ClearShippingPersonalData();

        if (first && !deleted && order.UserId is { } userId)
        {
            _db.AddNotification(userId, NotificationKinds.Book, title, text, "/sifarisler");
        }

        await _db.SaveChangesAsync(ct);
        if (first && !deleted && order.User is not null) _emails.EmailUser(order.User, title, text, "/sifarisler");
        return ToOrderDto(order);
    }

    public async Task<BookOrderDto> UndoShippedAsync(Guid orderId, CancellationToken ct)
    {
        var order = await LoadOrderAsync(orderId, ct);
        order.ShippedAt = null;
        order.TrackingCode = null;
        await _db.SaveChangesAsync(ct);
        return ToOrderDto(order);
    }

    private async Task<Order> LoadOrderAsync(Guid id, CancellationToken ct) =>
        await _db.Orders
            .Include(o => o.Items)
            .Include(o => o.User)
            .FirstOrDefaultAsync(o => o.Id == id && o.Status == OrderStatus.Paid
                                      && o.Items.Any(i => i.ItemType == CatalogItemType.Book), ct)
        ?? throw NotFoundException.For("Kitab sifarişi", id);

    private async Task<Book> LoadAsync(Guid id, CancellationToken ct) =>
        await _db.Books.FirstOrDefaultAsync(b => b.Id == id, ct) ?? throw NotFoundException.For("Kitab", id);

    private static void Apply(Book book, SaveBookRequest request)
    {
        book.Title = request.Title.Trim();
        book.Subject = request.Subject.Trim();
        book.Description = request.Description.Trim();
        book.Contents = string.Join('\n', request.Contents.Select(l => l.Trim()).Where(l => l.Length > 0));
        book.Price = request.Price;
        book.DeliveryFee = request.DeliveryFee;
        book.ExtraDeliveryFee = request.ExtraDeliveryFee;
        book.IsPublished = request.IsPublished;
    }

    private static BookDto ToDto(Book b) => new(
        b.Id, b.Title, b.Subject, b.Description,
        b.Contents.Split('\n', StringSplitOptions.RemoveEmptyEntries),
        b.Price, b.DeliveryFee, b.ExtraDeliveryFee,
        string.IsNullOrWhiteSpace(b.CoverPath) ? null : "/" + b.CoverPath.TrimStart('/'),
        b.IsPublished);

    private static BookOrderDto ToOrderDto(Order o) => new(
        o.Id, o.Code, o.PaidAt,
        o.Items.Where(i => i.ItemType == CatalogItemType.Book).Select(i => i.ToDto()).ToList(),
        o.DeliveryAmount,
        o.ToShippingDto()!,
        o.ShippedAt, o.TrackingCode);

    /// <summary>Köhnə faylın qalması əsas əməliyyatı pozmamalıdır — xəta yalnız qeyd olunur.</summary>
    private async Task DeleteFileQuietlyAsync(string? path, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            await _files.DeleteAsync(path, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Kitabın üz qabığı silinmədi: {Path}", path);
        }
    }
}
