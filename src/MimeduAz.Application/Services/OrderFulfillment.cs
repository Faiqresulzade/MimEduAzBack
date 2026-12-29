using System.Globalization;
using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Options;
using MimeduAz.Domain.Constants;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

/// <summary>
/// Sifarişi "ödənilib" edir və məhsula giriş verir. Həm pulsuz checkout, həm bank təsdiqi,
/// həm də fon status yoxlaması bunu çağırır — ona görə idempotentdir: artıq Paid olan
/// sifarişdə heç nə dəyişmir (giriş, səbət, qəbz iki dəfə verilmir).
/// </summary>
public sealed class OrderFulfillment
{
    private readonly IApplicationDbContext _db;
    private readonly IEmailQueue _emails;
    private readonly SellerOptions _seller;
    private readonly PaymentOptions _payment;
    private readonly ILogger<OrderFulfillment> _logger;

    public OrderFulfillment(
        IApplicationDbContext db,
        IEmailQueue emails,
        IOptions<SellerOptions> seller,
        IOptions<PaymentOptions> payment,
        ILogger<OrderFulfillment> logger)
    {
        _db = db;
        _emails = emails;
        _seller = seller.Value;
        _payment = payment.Value;
        _logger = logger;
    }

    /// <summary>
    /// Sifarişi Paid edir: təlimlərə qeydiyyat açılır, alınan məhsullar səbətdən çıxarılır.
    /// Resurs və sınaqlara giriş Paid sifarişdən oxunur, ayrıca addım lazım deyil.
    /// Müəllif payı da Paid sətirlərdən hesablanır. Dəyişiklik edildisə true.
    /// </summary>
    public async Task<bool> MarkPaidAsync(Order order, CancellationToken ct)
    {
        if (order.Status == OrderStatus.Paid)
        {
            return false;
        }

        order.Status = OrderStatus.Paid;
        order.PaidAt = DateTime.UtcNow;

        var userId = order.UserId;
        if (userId is not null)
        {
            var trainingIds = order.Items
                .Where(i => i.ItemType == CatalogItemType.Training)
                .Select(i => i.ItemId)
                .ToList();

            var enrolled = await _db.Enrollments
                .Where(e => e.UserId == userId && trainingIds.Contains(e.TrainingId))
                .Select(e => e.TrainingId)
                .ToListAsync(ct);

            foreach (var trainingId in trainingIds.Except(enrolled))
            {
                _db.Enrollments.Add(new Enrollment
                {
                    UserId = userId.Value,
                    TrainingId = trainingId,
                    ProgressPercent = 0,
                    Status = EnrollmentStatus.InProgress,
                    EnrolledAt = DateTime.UtcNow
                });

                if (await _db.HasDriveVideosAsync(trainingId, ct))
                {
                    var trainingName = order.Items.First(i => i.ItemType == CatalogItemType.Training && i.ItemId == trainingId).Name;
                    _db.AskDriveEmail(userId.Value, trainingId, trainingName);
                }
            }

            await GrantFoldersAsync(order, userId.Value, ct);
            await NotifyBookOrderAsync(order, userId.Value, ct);

            // Yalnız bu sifarişdə alınan məhsullar səbətdən çıxır - sonradan əlavə edilənlər qalır.
            var boughtKeys = order.Items.Select(i => new { i.ItemType, i.ItemId }).ToList();
            var cartItems = await _db.CartItems
                .Where(ci => ci.Cart!.UserId == userId)
                .ToListAsync(ct);
            _db.CartItems.RemoveRange(cartItems.Where(ci =>
                boughtKeys.Any(k => k.ItemType == ci.ItemType && k.ItemId == ci.ItemId)));
        }

        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Sifariş ödənildi. Kod: {Code}, Məbləğ: {Amount}", order.Code, order.TotalAmount);

        if (order.TotalAmount > 0)
        {
            await SendReceiptAsync(order, ct);
        }

        return true;
    }

    /// <summary>Kitab əl ilə poçta verilir: adminə iş, alıcıya təsdiq bildirişi.</summary>
    private async Task NotifyBookOrderAsync(Order order, Guid userId, CancellationToken ct)
    {
        var books = order.Items.Where(i => i.ItemType == CatalogItemType.Book).ToList();
        if (books.Count == 0) return;

        _db.AddNotification(
            userId, NotificationKinds.Book, "Kitab sifarişiniz qəbul olundu",
            $"Sifariş {order.Code}. Kitab poçta veriləndə bildiriş gələcək.", "/sifarisler");

        var adminIds = await _db.UserRoles
            .Where(ur => _db.Roles.Any(r => r.Id == ur.RoleId && r.Name == AppRoles.Admin))
            .Select(ur => ur.UserId)
            .ToListAsync(ct);
        foreach (var adminId in adminIds)
        {
            _db.AddNotification(
                adminId, NotificationKinds.Admin, "Yeni kitab sifarişi",
                $"{order.Code}: {order.ShippingName}, {order.ShippingRegion}. {books.Sum(b => b.Quantity)} kitab göndərilməlidir.",
                "/admin/kitablar");
        }
    }

    private async Task GrantFoldersAsync(Order order, Guid userId, CancellationToken ct)
    {
        foreach (var item in order.Items.Where(i => i.ItemType == CatalogItemType.Folder))
        {
            var folder = await _db.TeacherFolders.FirstOrDefaultAsync(f => f.Id == item.ItemId, ct);
            if (folder is null)
            {
                _logger.LogError("Ödənilmiş qovluq tapılmadı. Sifariş: {Code}, Qovluq: {FolderId}", order.Code, item.ItemId);
                continue;
            }

            var membership = await _db.ExtendFolderAsync(folder.Id, userId, folder.DurationDays, ct);
            _db.AddNotification(
                userId, NotificationKinds.Folder, $"«{folder.Name}» açıldı",
                FolderAccess.MemberText(membership), $"/qovluqlar/{folder.Id}");

            var name = await _db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstOrDefaultAsync(ct);
            var adminIds = await _db.UserRoles
                .Where(ur => _db.Roles.Any(r => r.Id == ur.RoleId && r.Name == AppRoles.Admin))
                .Select(ur => ur.UserId)
                .ToListAsync(ct);
            foreach (var adminId in adminIds)
            {
                _db.AddNotification(
                    adminId, NotificationKinds.Admin, "Qovluğa yeni ödəniş",
                    $"{name} — «{folder.Name}», {folder.DurationDays} gün. "
                    + (membership.DriveEmail is null
                        ? "Gmail-ini yazanda ayrıca bildiriş gələcək."
                        : $"Drive-da girişini yoxlayın: {membership.DriveEmail}"), "/admin/qovluqlar");
            }
        }
    }

    /// <summary>Qaytarılan sifarişdə təlim qeydiyyatı bağlanır; resurs/sınaq girişi Paid-dən asılı olduğu üçün özü bağlanır.</summary>
    public async Task RevokeAsync(Order order, CancellationToken ct)
    {
        if (order.UserId is null)
        {
            return;
        }

        // Qovluqda yalnız bu ödənişin verdiyi günlər geri alınır.
        foreach (var item in order.Items.Where(i => i.ItemType == CatalogItemType.Folder))
        {
            var membership = await _db.FolderMemberships
                .Include(m => m.Folder)
                .FirstOrDefaultAsync(m => m.FolderId == item.ItemId && m.UserId == order.UserId, ct);
            if (membership is not null)
            {
                membership.ExpiresAt = membership.ExpiresAt.AddDays(-membership.Folder!.DurationDays);
            }
        }

        var trainingIds = order.Items
            .Where(i => i.ItemType == CatalogItemType.Training)
            .Select(i => i.ItemId)
            .ToList();

        // Eyni təlim başqa ödənilmiş sifarişdə də alınıbsa qeydiyyat qalır.
        var stillPaid = await _db.OrderItems
            .Where(oi =>
                oi.OrderId != order.Id &&
                oi.ItemType == CatalogItemType.Training &&
                trainingIds.Contains(oi.ItemId) &&
                oi.Order!.UserId == order.UserId &&
                oi.Order.Status == OrderStatus.Paid)
            .Select(oi => oi.ItemId)
            .ToListAsync(ct);

        var revoke = trainingIds.Except(stillPaid).ToList();
        var enrollments = await _db.Enrollments
            .Include(e => e.User)
            .Include(e => e.Training)
            .Where(e => e.UserId == order.UserId && revoke.Contains(e.TrainingId))
            .ToListAsync(ct);

        // Ödəniş qaytarılıb: Drive-dakı icazəni yalnız admin geri ala bilər.
        foreach (var enrollment in enrollments.Where(e => e.DriveGrantedAt is not null))
        {
            var adminIds = await _db.UserRoles
                .Where(ur => _db.Roles.Any(r => r.Id == ur.RoleId && r.Name == AppRoles.Admin))
                .Select(ur => ur.UserId)
                .ToListAsync(ct);
            foreach (var adminId in adminIds)
            {
                _db.AddNotification(
                    adminId, NotificationKinds.Admin, "Drive-dan çıxarın: ödəniş qaytarılıb",
                    $"{enrollment.User?.FullName} ({enrollment.DriveEmail}) — «{enrollment.Training?.Name}».",
                    TrainingReminderService.Link);
            }
        }

        _db.Enrollments.RemoveRange(enrollments);
    }

    private async Task SendReceiptAsync(Order order, CancellationToken ct)
    {
        try
        {
            var email = await _db.Users
                .Where(u => u.Id == order.UserId)
                .Select(u => u.Email)
                .FirstOrDefaultAsync(ct);

            if (string.IsNullOrWhiteSpace(email))
            {
                return;
            }

            var az = CultureInfo.InvariantCulture;
            // Bakıda yay vaxtı yoxdur - sabit UTC+4 (ICU/timezone bazasından asılı olmasın).
            var paidAt = (order.PaidAt ?? DateTime.UtcNow).AddHours(4);
            var rows = string.Join(string.Empty, order.Items.Select(i =>
                $"<tr><td>{WebUtility.HtmlEncode(i.Name)}</td><td align=\"right\">{i.Price.ToString("0.00", az)} AZN</td></tr>"));

            if (order.DeliveryAmount > 0)
            {
                rows += $"<tr><td>Çatdırılma (poçt)</td><td align=\"right\">{order.DeliveryAmount.ToString("0.00", az)} AZN</td></tr>";
            }

            var hasBooks = order.Items.Any(i => i.ItemType == CatalogItemType.Book);
            var productNote = (hasBooks
                    ? $"Kitab poçtla göndəriləcək: {WebUtility.HtmlEncode(order.ShippingRegion)}, {WebUtility.HtmlEncode(order.ShippingAddress)}. "
                    : string.Empty)
                + (order.Items.Any(i => i.ItemType != CatalogItemType.Book) ? "Alınan məhsullar hesabınızda açıqdır: " : "Sifarişin vəziyyəti: ");

            var body = $"""
                <div style="font-family:Segoe UI,Arial,sans-serif;font-size:14px;color:#1F2937">
                  <h2 style="color:#1B2A5B;margin:0 0 12px">Ödəniş qəbzi — sifariş {WebUtility.HtmlEncode(order.Code)}</h2>
                  <p>Tarix: {paidAt:dd.MM.yyyy HH:mm} (Bakı vaxtı)</p>
                  <table cellpadding="6" style="border-collapse:collapse;min-width:320px">
                    {rows}
                    <tr><td><b>Cəmi</b></td><td align="right"><b>{order.TotalAmount.ToString("0.00", az)} AZN</b></td></tr>
                  </table>
                  <p>
                    Kart: {WebUtility.HtmlEncode(order.CardMask ?? "—")}<br>
                    RRN: {WebUtility.HtmlEncode(order.Rrn ?? "—")} · Təsdiq kodu: {WebUtility.HtmlEncode(order.ApprovalCode ?? "—")}
                  </p>
                  <p>{productNote}<a href="{_payment.SiteUrl.TrimEnd('/')}/sifarisler">Sifarişlərim</a></p>
                  <p style="color:#6B7280;font-size:12px">
                    Satıcı: {WebUtility.HtmlEncode(_seller.Name)} · VÖEN: {WebUtility.HtmlEncode(_seller.Voen)}<br>
                    {WebUtility.HtmlEncode(_seller.Address)} · {WebUtility.HtmlEncode(_seller.Phone)} · {WebUtility.HtmlEncode(_seller.Email)}
                  </p>
                </div>
                """;

            if (!_emails.TryEnqueue(new EmailMessage(new[] { email }, $"MIMEDU.AZ — ödəniş qəbzi {order.Code}", body)))
            {
                _logger.LogWarning("Qəbz məktubu növbəyə düşmədi. Sifariş: {Code}", order.Code);
            }
        }
        catch (Exception ex)
        {
            // Qəbz göndərilməsə də ödəniş artıq qeydə alınıb.
            _logger.LogError(ex, "Qəbz məktubu hazırlanmadı. Sifariş: {Code}", order.Code);
        }
    }
}
