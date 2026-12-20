using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MimeduAz.Application.Common.Interfaces;

namespace MimeduAz.Infrastructure.Images;

/// <summary>
/// Server başlayanda bir dəfə: əvvəllər sıxılmadan yüklənmiş posterləri WEBP-ə çevirir.
/// Artıq .webp olanlara toxunmur, ona görə hər başlanğıcda təkrar işləsə də zərərsizdir.
/// </summary>
public sealed class PosterBackfillWorker : BackgroundService
{
    /// <summary>Son çevirmənin qısa nəticəsi (müvəqqəti diaqnostika, şəxsi məlumat yoxdur).</summary>
    public static string Status { get; private set; } = "waiting";

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<PosterBackfillWorker> _logger;

    public PosterBackfillWorker(IServiceScopeFactory scopes, ILogger<PosterBackfillWorker> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(90), stoppingToken);
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var files = scope.ServiceProvider.GetRequiredService<IFileStorageService>();
            var images = scope.ServiceProvider.GetRequiredService<IPosterImageProcessor>();
            Status = "running";

            foreach (var t in await db.Trainings.Where(t => t.PosterPath != null && !t.PosterPath.EndsWith(".webp")).ToListAsync(stoppingToken))
            {
                t.PosterPath = await ConvertAsync(files, images, t.PosterPath!, "uploads/trainings", stoppingToken);
                await db.SaveChangesAsync(stoppingToken);
            }

            foreach (var f in await db.TeacherFolders.Where(f => f.PosterPath != null && !f.PosterPath.EndsWith(".webp")).ToListAsync(stoppingToken))
            {
                f.PosterPath = await ConvertAsync(files, images, f.PosterPath!, "uploads/folders", stoppingToken);
                await db.SaveChangesAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Server dayanır.
        }
        catch (Exception ex)
        {
            Status = "fail:" + ex.GetType().Name;
            _logger.LogError(ex, "Köhnə posterlər sıxılmadı.");
        }
    }

    private async Task<string> ConvertAsync(
        IFileStorageService files, IPosterImageProcessor images, string path, string folder, CancellationToken ct)
    {
        try
        {
            await using var original = await files.GetAsync(path, ct);
            using var compressed = await images.CompressAsync(original, ct);
            if (compressed is null || compressed.Length == 0)
            {
                Status = "nocompress:" + PosterImageProcessor.LastError;
                return path;
            }

            var name = Path.GetFileNameWithoutExtension(path);
            var newPath = await files.SaveAsync(compressed, name + ".webp", ct, folder);
            Status = "ok";
            _logger.LogInformation("Poster sıxıldı: {Old} → {New} ({Bytes} bayt)", path, newPath, compressed.Length);
            try
            {
                await files.DeleteAsync(path, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Köhnə poster silinmədi: {Path}", path);
            }

            return newPath;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Status = "convert:" + ex.GetType().Name;
            _logger.LogWarning(ex, "Poster sıxılmadı: {Path}", path);
            return path;
        }
    }
}
