using Microsoft.EntityFrameworkCore;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Domain.Constants;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

public interface ITrainingReminderService
{
    /// <summary>Vaxtı bitmiş təlim və köhnə tarixli poster barədə adminə bildiriş yazır.</summary>
    Task RemindAdminsAsync(CancellationToken ct);
}

/// <summary>İş görülənə qədər hər 3 gündən bir təkrar xatırladır. Ayrıca sütun yoxdur: son bildirişin tarixinə baxılır.</summary>
public sealed class TrainingReminderService : ITrainingReminderService
{
    public const string Link = "/admin/telimler";

    private static readonly TimeSpan RepeatAfter = TimeSpan.FromDays(3);

    private readonly IApplicationDbContext _db;
    private readonly INotificationService _notifications;

    public TrainingReminderService(IApplicationDbContext db, INotificationService notifications)
    {
        _db = db;
        _notifications = notifications;
    }

    public async Task RemindAdminsAsync(CancellationToken ct)
    {
        // Pul ödəyən gözləyir, ona görə hər gün xatırladılır. İlk bildiriş Gmail yazılanda dərhal gedib.
        var dayAgo = DateTime.UtcNow.AddDays(-1);
        var waiting = await _db.Enrollments.CountAsync(
            e => e.DriveEmail != null && e.DriveGrantedAt == null && e.DriveRequestedAt < dayAgo
                && e.Training!.Lessons.Any(l => l.VideoUrl != null && l.VideoUrl.Contains(DriveVideos.Host)), ct);
        if (waiting > 0)
        {
            await RemindAsync(
                "Drive girişi gözləyən var",
                $"{waiting} müəllim bir gündən çoxdur videoya giriş gözləyir. Təlimdə «Qeydiyyatlar» bölməsinə baxın.",
                ct, TimeSpan.FromDays(1));
        }

        // Bakı vaxtı ilə bu gün: son günü dünən və ya əvvəl olan təlim bitib.
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(4));
        var trainings = await _db.Trainings
            .AsNoTracking()
            .Where(t => !t.IsArchived
                && (t.PosterOutdated || (t.Format != TrainingFormat.Video && (t.EndDate ?? t.StartDate) < today)))
            .Select(t => new { t.Name, t.PosterOutdated, Ended = t.Format != TrainingFormat.Video && (t.EndDate ?? t.StartDate) < today })
            .ToListAsync(ct);

        foreach (var training in trainings)
        {
            // Əvvəl təlimin taleyi həll olunur, poster ondan asılıdır.
            if (training.Ended)
            {
                await RemindAsync(
                    $"Vaxtı bitib: {training.Name}",
                    "Təlim keçirilib, amma hələ satışdadır və posterdə köhnə tarix görünür. «Keçirilib» basıb seçin: "
                    + "təkrar olunacaqsa arxivə, olunmayacaqsa videoyazı kimi qalsın.",
                    ct);
            }
            else
            {
                await RemindAsync(
                    $"Posteri dəyişin: {training.Name}",
                    "Posterdə köhnə tarix qalıb. «Posteri düzəlt» basıb tarixin üstünə yeni yazı qoyun və ya yeni poster yükləyin.",
                    ct);
            }
        }
    }

    private async Task RemindAsync(string title, string body, CancellationToken ct, TimeSpan? repeat = null)
    {
        if (title.Length > 200) title = title[..200];
        var since = DateTime.UtcNow - (repeat ?? RepeatAfter);
        if (await _db.UserNotifications.AnyAsync(
                n => n.Kind == NotificationKinds.Admin && n.Title == title && n.CreatedAt > since, ct))
        {
            return;
        }

        await _notifications.NotifyAdminsAsync(title, body, Link, ct);
    }
}
