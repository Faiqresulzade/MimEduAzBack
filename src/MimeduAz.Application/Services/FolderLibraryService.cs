using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Options;
using MimeduAz.Contracts.Folders;

namespace MimeduAz.Application.Services;

/// <summary>
/// Müəllim qovluğunun sənədləri saytda: Drive-dakı qovluq ağacı güzgü kimi göstərilir, hər endirmədə
/// müəllimin gizli izi olan nüsxə hazırlanır. Orijinal fayl müəllimə heç vaxt verilmir.
/// </summary>
public interface IFolderLibraryService
{
    Task<FolderLibraryDto> ListAsync(Guid folderId, string? parentId, CancellationToken ct);
    Task<FolderLibraryFile> DownloadAsync(Guid folderId, string fileId, string? format, CancellationToken ct);

    Task<FolderLibraryStatusDto> StatusAsync(CancellationToken ct);
    Task<TraceResultDto> TraceFileAsync(byte[] content, string fileName, CancellationToken ct);
    Task<TraceResultDto> TraceTextAsync(string text, CancellationToken ct);
}

public static class TraceCodes
{
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"; // Crockford base32

    /// <summary>İstifadəçinin dəyişməz 8 simvollu kodu (40 bit). Sirr dəyişməsə həmişə eynidir.</summary>
    public static string For(Guid userId, string secret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hash = hmac.ComputeHash(userId.ToByteArray());
        ulong bits = 0;
        for (var i = 0; i < 5; i++) bits = (bits << 8) | hash[i];
        var chars = new char[8];
        for (var i = 7; i >= 0; i--)
        {
            chars[i] = Alphabet[(int)(bits & 31)];
            bits >>= 5;
        }
        return new string(chars);
    }

    public static bool IsCode(string s) => s.Length == 8 && s.All(c => Alphabet.Contains(c));

    /// <summary>Görünən forma: MM-XXXX-XXXX.</summary>
    public static string Display(string code) => $"MM-{code[..4]}-{code[4..]}";
}

public sealed partial class FolderLibraryService : IFolderLibraryService
{
    private const int MaxDepth = 20;

    private const string Pdf = "application/pdf";
    private const string Docx = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string Pptx = "application/vnd.openxmlformats-officedocument.presentationml.presentation";
    private const string GoogleDoc = "application/vnd.google-apps.document";
    private const string GoogleSheet = "application/vnd.google-apps.spreadsheet";
    private const string GoogleSlides = "application/vnd.google-apps.presentation";

    private static readonly Dictionary<string, string> FormatMimes = new()
    {
        ["pdf"] = Pdf, ["docx"] = Docx, ["xlsx"] = Xlsx, ["pptx"] = Pptx,
    };

    private readonly IApplicationDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IDriveClient _drive;
    private readonly IDocumentMarker _marker;
    private readonly GoogleDriveOptions _options;
    private readonly string _secret;
    private readonly ILogger<FolderLibraryService> _logger;

    public FolderLibraryService(
        IApplicationDbContext db,
        ICurrentUserService currentUser,
        IDriveClient drive,
        IDocumentMarker marker,
        IOptions<GoogleDriveOptions> options,
        IOptions<JwtOptions> jwt,
        ILogger<FolderLibraryService> logger)
    {
        _db = db;
        _currentUser = currentUser;
        _drive = drive;
        _marker = marker;
        _options = options.Value;
        _secret = string.IsNullOrWhiteSpace(_options.TraceSecret) ? jwt.Value.SecretKey : _options.TraceSecret!;
        _logger = logger;
    }

    public async Task<FolderLibraryStatusDto> StatusAsync(CancellationToken ct)
    {
        if (!_drive.IsConfigured)
        {
            return new FolderLibraryStatusDto(false, null,
                _drive.ConfigProblem ?? "Serverdə Drive açarı yoxdur (Render: GoogleDrive__ServiceAccountJson).",
                Array.Empty<FolderDriveCheckDto>());
        }

        var folders = await _db.TeacherFolders.AsNoTracking()
            .OrderBy(f => f.Name)
            .Select(f => new { f.Id, f.Name, f.DriveUrl })
            .ToListAsync(ct);

        var checks = new List<FolderDriveCheckDto>();
        foreach (var f in folders)
        {
            var (ok, message) = await CheckAsync(f.DriveUrl, ct);
            checks.Add(new FolderDriveCheckDto(f.Id, f.Name, ok, message));
        }
        return new FolderLibraryStatusDto(true, _drive.ServiceAccountEmail, null, checks);
    }

    private async Task<(bool Ok, string Message)> CheckAsync(string? driveUrl, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(driveUrl)) return (false, "Drive linki yazılmayıb.");
        var id = DriveFolderId(driveUrl);
        if (id is null) return (false, "Link Drive qovluğunun linki deyil.");
        try
        {
            var item = await _drive.GetAsync(id, ct);
            if (item is null) return (false, "Qovluq bu ünvanla hələ paylaşılmayıb.");
            if (!item.IsFolder) return (false, "Link qovluğa yox, fayla aparır.");
            var count = (await _drive.ListChildrenAsync(item.EffectiveId, ct)).Count;
            return (true, count == 0 ? "Oxunur, amma boşdur." : $"Oxunur: içində {count} qovluq və fayl.");
        }
        catch (AppException ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<FolderLibraryDto> ListAsync(Guid folderId, string? parentId, CancellationToken ct)
    {
        var rootId = await RequireAccessAsync(folderId, ct);
        if (rootId is null)
        {
            return new FolderLibraryDto(false, "Bu qovluğun sənədləri hələ sayta qoşulmayıb.",
                Array.Empty<FolderLibraryCrumbDto>(), Array.Empty<FolderLibraryItemDto>());
        }

        var targetId = string.IsNullOrWhiteSpace(parentId) ? rootId : parentId!;
        var target = await _drive.GetAsync(targetId, ct);
        if (target is null)
        {
            _logger.LogWarning("Drive qovluğu oxunmadı: {DriveId} (xidmət hesabına paylaşılmayıb?)", targetId);
            return new FolderLibraryDto(false,
                "Sənədlər müvəqqəti açılmır. Bir az sonra yenidən yoxlayın.",
                Array.Empty<FolderLibraryCrumbDto>(), Array.Empty<FolderLibraryItemDto>());
        }
        if (!target.IsFolder) throw new BadRequestException("Bu qovluq deyil.");

        var path = await PathToRootAsync(target, rootId, ct)
                   ?? throw NotFoundException.For("Qovluq", targetId);

        var listId = target.EffectiveId;
        var children = await _drive.ListChildrenAsync(listId, ct);
        var items = children
            .OrderByDescending(c => c.IsFolder)
            // Saytdan verilməyən fayllar (video və s.) siyahının sonunda.
            .ThenBy(c => !c.IsFolder && FormatsFor(c.EffectiveMime, c.Name).Count == 0)
            .ThenBy(c => c.Name, NaturalNameComparer.Instance)
            .Select(c => new FolderLibraryItemDto(
                c.Id, c.Name, c.IsFolder, c.IsFolder ? Array.Empty<string>() : FormatsFor(c.EffectiveMime, c.Name),
                c.Size, c.ModifiedTime))
            .ToList();

        return new FolderLibraryDto(true, null, path, items);
    }

    public async Task<FolderLibraryFile> DownloadAsync(Guid folderId, string fileId, string? format, CancellationToken ct)
    {
        var rootId = await RequireAccessAsync(folderId, ct)
                     ?? throw new NotFoundException("Bu qovluğun sənədləri hələ sayta qoşulmayıb.");

        var item = await _drive.GetAsync(fileId, ct) ?? throw new NotFoundException("Fayl tapılmadı.");
        if (item.IsFolder) throw new BadRequestException("Qovluğu bütöv endirmək olmur, faylları bir-bir seçin.");
        if (await PathToRootAsync(item, rootId, ct) is null) throw new NotFoundException("Fayl tapılmadı.");

        var mime = item.EffectiveMime;
        var formats = FormatsFor(mime, item.Name);
        if (formats.Count == 0)
        {
            throw new BadRequestException("Bu fayl növü saytdan verilmir. Yalnız PDF, Word, Excel və PowerPoint faylları.");
        }
        var chosen = string.IsNullOrWhiteSpace(format) ? formats[0] : format!.Trim().ToLowerInvariant();
        if (!formats.Contains(chosen)) throw new BadRequestException("Bu fayl həmin formatda verilmir.");

        if (item.Size is { } size && size > _options.MaxFileMb * 1024L * 1024L)
        {
            throw new BadRequestException($"Fayl çox böyükdür (maks. {_options.MaxFileMb} MB).");
        }

        var userId = _currentUser.RequireUserId();
        var mark = new TraceMark(TraceCodes.For(userId, _secret), userId);

        var bytes = mime.StartsWith("application/vnd.google-apps.", StringComparison.Ordinal)
            ? await _drive.ExportAsync(item.EffectiveId, FormatMimes[chosen], ct)
            : await _drive.DownloadAsync(item.EffectiveId, ct);

        byte[] marked;
        try
        {
            marked = chosen == "pdf" ? _marker.MarkPdf(bytes, mark) : _marker.MarkOffice(bytes, chosen, mark);
        }
        catch (Exception ex) when (ex is not AppException)
        {
            // İzsiz nüsxə vermirik: orijinalın yayılmasının qarşısını almaq məqsəddir.
            _logger.LogError(ex, "Sənədə iz qoyulmadı: {DriveId} {Name}", item.EffectiveId, item.Name);
            throw new BadRequestException("Bu fayl hazırlana bilmədi. Adminə bildirin.");
        }

        _logger.LogInformation("Qovluq sənədi endirildi: folder={FolderId} file={DriveId} user={UserId} code={Code}",
            folderId, item.EffectiveId, userId, mark.Code);

        var baseName = Path.GetFileNameWithoutExtension(item.Name);
        if (string.IsNullOrWhiteSpace(baseName)) baseName = "sened";
        return new FolderLibraryFile(marked, $"{baseName}.{chosen}", FormatMimes[chosen]);
    }

    public async Task<TraceResultDto> TraceFileAsync(byte[] content, string fileName, CancellationToken ct)
    {
        IReadOnlyList<FoundTrace> found;
        try
        {
            found = _marker.Read(content, fileName);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "İz oxunmadı: {Name}", fileName);
            found = Array.Empty<FoundTrace>();
        }
        return await ResolveAsync(found, ct);
    }

    public Task<TraceResultDto> TraceTextAsync(string text, CancellationToken ct) =>
        ResolveAsync(_marker.ReadText(text ?? string.Empty), ct);

    // --- daxili ---

    /// <summary>Girişi yoxlayır və qovluğun Drive kök Id-sini qaytarır (yoxdursa null).</summary>
    private async Task<string?> RequireAccessAsync(Guid folderId, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var folder = await _db.TeacherFolders.AsNoTracking().FirstOrDefaultAsync(f => f.Id == folderId, ct)
                     ?? throw NotFoundException.For("Qovluq", folderId);

        if (!_currentUser.IsAdmin)
        {
            var now = DateTime.UtcNow;
            var active = await _db.FolderMemberships.AnyAsync(
                m => m.FolderId == folderId && m.UserId == userId && m.ExpiresAt > now, ct);
            if (!active) throw new ForbiddenException("Bu qovluğa girişiniz yoxdur və ya müddəti bitib.");
            await _db.EnsureFolderTeacherAsync(userId, folder.Subject, ct);
        }

        if (!_drive.IsConfigured) return null;
        return DriveFolderId(folder.DriveUrl);
    }

    /// <summary>Drive linkindən qovluq Id-si: .../folders/{id} və ya ?id={id}.</summary>
    public static string? DriveFolderId(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var m = FolderUrlRegex().Match(url);
        if (m.Success) return m.Groups[1].Value;
        m = IdParamRegex().Match(url);
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>Elementdən kökə qədər yol. Element kökün içində deyilsə null.</summary>
    private async Task<List<FolderLibraryCrumbDto>?> PathToRootAsync(DriveItem item, string rootId, CancellationToken ct)
    {
        var chain = new List<FolderLibraryCrumbDto>();
        var current = item;
        for (var depth = 0; depth < MaxDepth; depth++)
        {
            if (current.Id == rootId || current.EffectiveId == rootId)
            {
                chain.Add(new FolderLibraryCrumbDto(current.Id, current.Name));
                chain.Reverse();
                return chain;
            }
            if (current.IsFolder) chain.Add(new FolderLibraryCrumbDto(current.Id, current.Name));

            var parentId = current.Parents.FirstOrDefault();
            if (parentId is null) return null;
            var parent = await _drive.GetAsync(parentId, ct);
            if (parent is null) return null;
            current = parent;
        }
        return null;
    }

    private static IReadOnlyList<string> FormatsFor(string mime, string name)
    {
        var ext = Path.GetExtension(name).TrimStart('.').ToLowerInvariant();
        return mime switch
        {
            Pdf => new[] { "pdf" },
            Docx => new[] { "docx" },
            Xlsx => new[] { "xlsx" },
            Pptx => new[] { "pptx" },
            GoogleDoc => new[] { "docx", "pdf" },
            GoogleSheet => new[] { "xlsx", "pdf" },
            GoogleSlides => new[] { "pptx", "pdf" },
            _ when ext is "pdf" or "docx" or "xlsx" or "pptx" => new[] { ext },
            _ => Array.Empty<string>(),
        };
    }

    private async Task<TraceResultDto> ResolveAsync(IReadOnlyList<FoundTrace> found, CancellationToken ct)
    {
        if (found.Count == 0)
        {
            return new TraceResultDto(false, null, null, null, null, null, null, Array.Empty<string>(),
                "Bu sənəddə iz tapılmadı. Sənəd saytdan endirilməyib və ya üzərində çox dəyişiklik edilib.");
        }

        // Əvvəl birbaşa istifadəçi Id-si (fayl xassələrindən), sonra kodla axtarış.
        foreach (var trace in found.Where(t => t.UserId is not null))
        {
            var byId = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == trace.UserId, ct);
            if (byId is not null && TraceCodes.For(byId.Id, _secret) == trace.Code)
            {
                return await ResultAsync(byId.Id, byId.FullName, byId.Email, byId.PhoneNumber, trace, ct);
            }
        }

        var codes = found.Select(f => f.Code).Distinct().ToHashSet();
        var users = await _db.Users.AsNoTracking()
            .Select(u => new { u.Id, u.FullName, u.Email, u.PhoneNumber })
            .ToListAsync(ct);
        foreach (var u in users)
        {
            var code = TraceCodes.For(u.Id, _secret);
            if (codes.Contains(code))
            {
                return await ResultAsync(u.Id, u.FullName, u.Email, u.PhoneNumber, found.First(f => f.Code == code), ct);
            }
        }

        var first = found[0];
        return new TraceResultDto(false, TraceCodes.Display(first.Code), first.Where, null, null, null, null,
            Array.Empty<string>(), "İz tapıldı, amma heç bir istifadəçiyə uyğun gəlmir (hesab silinib ola bilər).");
    }

    private async Task<TraceResultDto> ResultAsync(
        Guid userId, string fullName, string? email, string? phone, FoundTrace trace, CancellationToken ct)
    {
        var folders = await _db.FolderMemberships.AsNoTracking()
            .Where(m => m.UserId == userId)
            .Select(m => m.Folder!.Name)
            .ToListAsync(ct);
        return new TraceResultDto(true, TraceCodes.Display(trace.Code), trace.Where, userId, fullName, email, phone,
            folders, $"Bu nüsxə {fullName} adına endirilib.");
    }

    [GeneratedRegex(@"/folders/([A-Za-z0-9_-]{10,})")]
    private static partial Regex FolderUrlRegex();

    [GeneratedRegex(@"[?&]id=([A-Za-z0-9_-]{10,})")]
    private static partial Regex IdParamRegex();
}
