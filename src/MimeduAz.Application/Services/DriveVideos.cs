using Microsoft.EntityFrameworkCore;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Domain.Constants;

namespace MimeduAz.Application.Services;

/// <summary>
/// Təlimin Google Drive-dakı videoları: Drive-da «Məhdud» qalır, admin hər yazılanın Gmail-i ilə ayrıca paylaşır.
/// Saytda link yalnız admin «Giriş verildi» deyəndən sonra görünür. YouTube/Vimeo linklərinə aid deyil.
/// </summary>
public static class DriveVideos
{
    public const string Host = "drive.google.com";

    public static bool IsDrive(string? url) => url?.Contains(Host, StringComparison.OrdinalIgnoreCase) == true;

    public static Task<bool> HasDriveVideosAsync(this IApplicationDbContext db, Guid trainingId, CancellationToken ct) =>
        db.TrainingLessons.AnyAsync(l => l.TrainingId == trainingId && l.VideoUrl != null && l.VideoUrl.Contains(Host), ct);

    /// <summary>«Gmail-inizi yazın» bildirişi. Bazaya çağıranın SaveChanges-i ilə yazılır.</summary>
    public static void AskDriveEmail(this IApplicationDbContext db, Guid userId, Guid trainingId, string trainingName) =>
        db.AddNotification(
            userId, NotificationKinds.Folder, "Videolar üçün Gmail-inizi yazın",
            $"«{trainingName}» təliminin videoları Google Drive-dadır. Gmail ünvanınızı yazın, sizə giriş verək.",
            $"/telimler/{trainingId}/dersler");
}
