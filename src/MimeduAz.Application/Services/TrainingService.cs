using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common.Options;
using MimeduAz.Application.Common;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Mappings;
using MimeduAz.Contracts.Trainings;
using MimeduAz.Domain.Constants;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

public sealed class TrainingService : ITrainingService
{
    private const string ReplaceMode = "replace";

    private readonly IApplicationDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private const string PosterFolder = "uploads/trainings";

    private readonly ICertificateService _certificates;
    private readonly IFileStorageService _files;
    private readonly IPosterImageProcessor _posters;
    private readonly INotificationService _notifications;
    private readonly FileStorageOptions _storage;
    private readonly ILogger<TrainingService> _logger;

    public TrainingService(
        IApplicationDbContext db,
        ICurrentUserService currentUser,
        ICertificateService certificates,
        IFileStorageService files,
        IPosterImageProcessor posters,
        INotificationService notifications,
        IOptions<FileStorageOptions> storage,
        ILogger<TrainingService> logger)
    {
        _db = db;
        _currentUser = currentUser;
        _certificates = certificates;
        _files = files;
        _posters = posters;
        _notifications = notifications;
        _storage = storage.Value;
        _logger = logger;
    }

    public async Task<TrainingDetailDto> SetPosterAsync(Guid id, TrainingPosterUpload poster, CancellationToken ct)
    {
        ValidatePoster(poster);

        var training = await _db.Trainings
            .Include(t => t.SyllabusItems)
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw NotFoundException.For("Təlim", id);

        var oldPath = training.PosterPath;
        using (var compressed = await _posters.CompressAsync(poster.Content, ct))
        {
            // Sıxılmasa (oxunmayan şəkil) orijinal saxlanılır.
            if (compressed is null) poster.Content.Position = 0;
            training.PosterPath = compressed is null
                ? await _files.SaveAsync(poster.Content, poster.FileName, ct, PosterFolder)
                : await _files.SaveAsync(compressed, Path.GetFileNameWithoutExtension(poster.FileName) + ".webp", ct, PosterFolder);
        }
        training.PosterOutdated = false;
        await _db.SaveChangesAsync(ct);

        await DeleteFileQuietlyAsync(oldPath, ct);
        _logger.LogInformation("Təlim posteri yükləndi. TrainingId: {TrainingId}", id);

        return await ToDetailAsync(training, ct);
    }

    public async Task<TrainingDetailDto> RemovePosterAsync(Guid id, CancellationToken ct)
    {
        var training = await _db.Trainings
            .Include(t => t.SyllabusItems)
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw NotFoundException.For("Təlim", id);

        var oldPath = training.PosterPath;
        training.PosterPath = null;
        training.PosterOutdated = false;
        await _db.SaveChangesAsync(ct);

        await DeleteFileQuietlyAsync(oldPath, ct);
        return await ToDetailAsync(training, ct);
    }

    public async Task<TrainingDetailDto> KeepPosterAsync(Guid id, CancellationToken ct)
    {
        var training = await _db.Trainings
            .Include(t => t.SyllabusItems)
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw NotFoundException.For("Təlim", id);

        training.PosterOutdated = false;
        await _db.SaveChangesAsync(ct);
        return await ToDetailAsync(training, ct);
    }

    private async Task<TrainingDetailDto> ToDetailAsync(Training training, CancellationToken ct)
    {
        var seatsTaken = await _db.Enrollments.CountAsync(e => e.TrainingId == training.Id, ct);
        var lessonCount = await _db.TrainingLessons.CountAsync(l => l.TrainingId == training.Id, ct);
        return training.ToDetailDto(seatsTaken, lessonCount, isEnrolled: false, await ExamIdAsync(training.Id, ct));
    }

    private async Task<Guid?> ExamIdAsync(Guid trainingId, CancellationToken ct) =>
        await _db.Exams.Where(e => e.TrainingId == trainingId).Select(e => (Guid?)e.Id).FirstOrDefaultAsync(ct);

    private void ValidatePoster(TrainingPosterUpload poster)
    {
        if (poster.Length <= 0)
        {
            throw new ValidationFailedException("file", "Şəkil boşdur.");
        }

        if (poster.Length > _storage.MaxImageSizeBytes)
        {
            var limitMb = _storage.MaxImageSizeBytes / (1024 * 1024);
            throw new ValidationFailedException("file", $"Şəklin ölçüsü {limitMb} MB-dan çox ola bilməz.");
        }

        var extension = Path.GetExtension(poster.FileName);
        if (string.IsNullOrWhiteSpace(extension)
            || !_storage.AllowedImageExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
        {
            var allowed = string.Join(", ", _storage.AllowedImageExtensions);
            throw new ValidationFailedException("file", $"Yalnız bu formatlar qəbul olunur: {allowed}.");
        }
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
            _logger.LogWarning(ex, "Poster faylı silinmədi: {Path}", path);
        }
    }

    public async Task<IReadOnlyList<TrainingDto>> GetAsync(CancellationToken ct)
    {
        // Arxivdəki təlimi admin və ona yazılmış istifadəçi görür ("Təlimlərim" bu siyahıdan qurulur);
        // frontend kataloqda IsArchived olanları göstərmir.
        var includeArchived = _currentUser.IsAdmin;
        var userId = _currentUser.UserId;
        // Şagird yalnız (hesabı dəyişməzdən əvvəl) yazıldığı təlimi görür.
        var isPupil = _currentUser.IsPupil;

        var trainings = await _db.Trainings
            .AsNoTracking()
            .Where(t => includeArchived
                || (!t.IsArchived && !isPupil)
                || (userId != null && t.Enrollments.Any(e => e.UserId == userId)))
            .OrderBy(t => t.Format)
            .ThenBy(t => t.Name)
            .Select(t => new
            {
                Training = t,
                SeatsTaken = t.Enrollments.Count,
                LessonCount = t.Lessons.Count,
                DrivePending = includeArchived && t.Lessons.Any(l => l.VideoUrl != null && l.VideoUrl.Contains(DriveVideos.Host))
                    ? t.Enrollments.Count(e => e.DriveEmail != null && e.DriveGrantedAt == null)
                    : 0,
                ExamId = _db.Exams.Where(e => e.TrainingId == t.Id).Select(e => (Guid?)e.Id).FirstOrDefault()
            })
            .ToListAsync(ct);

        return trainings.Select(x => x.Training.ToDto(x.SeatsTaken, x.LessonCount, x.ExamId) with { DrivePending = x.DrivePending }).ToList();
    }

    public async Task<TrainingDetailDto> GetByIdAsync(Guid id, CancellationToken ct)
    {
        var training = await _db.Trainings
            .AsNoTracking()
            .Include(t => t.SyllabusItems)
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw NotFoundException.For("Təlim", id);

        var seatsTaken = await _db.Enrollments.CountAsync(e => e.TrainingId == id, ct);
        var lessonCount = await _db.TrainingLessons.CountAsync(l => l.TrainingId == id, ct);

        var isEnrolled = _currentUser.UserId is { } userId
            && await _db.Enrollments.AnyAsync(e => e.TrainingId == id && e.UserId == userId, ct);

        if (!isEnrolled) _currentUser.EnsureNotPupil();

        return training.ToDetailDto(seatsTaken, lessonCount, isEnrolled, await ExamIdAsync(id, ct));
    }

    public async Task<TrainingDetailDto> CreateAsync(CreateTrainingRequest request, CancellationToken ct)
    {
        var training = new Training
        {
            Name = request.Name.Trim(),
            Format = request.Format,
            Description = request.Description.Trim(),
            Price = request.Price,
            DurationHours = request.DurationHours,
            MetaLabel = request.MetaLabel.Trim(),
            // Yer limiti yalnız canlı təlimlərdə mənalıdır; onlayn/video limitsizdir.
            SeatLimit = request.Format == TrainingFormat.Live ? request.SeatLimit : null,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            CreatedAt = DateTime.UtcNow
        };

        var lessonIndex = 0;
        foreach (var lesson in request.Lessons)
        {
            training.Lessons.Add(new TrainingLesson
            {
                TrainingId = training.Id,
                OrderIndex = lessonIndex++,
                Title = lesson.Title.Trim(),
                Description = lesson.Description.Trim(),
                VideoUrl = string.IsNullOrWhiteSpace(lesson.VideoUrl) ? null : lesson.VideoUrl.Trim(),
                DurationMinutes = lesson.DurationMinutes
            });
        }

        // Proqram maddələri göndərilməyibsə dərs başlıqlarından qurulur -
        // admin eyni siyahını iki dəfə yazmasın deyə.
        var syllabusTexts = request.Syllabus.Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        if (syllabusTexts.Count == 0)
        {
            syllabusTexts = request.Lessons
                .Where(l => !string.IsNullOrWhiteSpace(l.Title))
                .Select(l => l.Title)
                .ToList();
        }

        var order = 0;
        foreach (var text in syllabusTexts)
        {
            training.SyllabusItems.Add(new TrainingSyllabusItem
            {
                TrainingId = training.Id,
                OrderIndex = order++,
                Text = text.Trim()
            });
        }

        _db.Trainings.Add(training);
        await _db.SaveChangesAsync(ct);

        return training.ToDetailDto(seatsTaken: 0, training.Lessons.Count, isEnrolled: false);
    }

    public async Task<TrainingDetailDto> UpdateAsync(
        Guid id,
        UpdateTrainingRequest request,
        CancellationToken ct)
    {
        var training = await _db.Trainings
            .Include(t => t.SyllabusItems)
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw NotFoundException.For("Təlim", id);

        var seatsTaken = await _db.Enrollments.CountAsync(e => e.TrainingId == id, ct);

        // Limiti artıq yazılmış adamdan aşağı salmaq mövcud qeydiyyatları etibarsız edərdi.
        if (request.SeatLimit is { } limit && limit < seatsTaken)
        {
            throw new ConflictException(
                $"Yer limiti mövcud qeydiyyat sayından ({seatsTaken}) az ola bilməz.");
        }

        training.Name = request.Name.Trim();
        training.Format = request.Format;
        training.Description = request.Description.Trim();
        training.Price = request.Price;
        training.DurationHours = request.DurationHours;
        training.MetaLabel = request.MetaLabel.Trim();
        training.SeatLimit = request.Format == TrainingFormat.Live ? request.SeatLimit : null;
        training.StartDate = request.StartDate;
        training.EndDate = request.EndDate;

        if (request.Syllabus is not null)
        {
            ReplaceSyllabus(training, request.Syllabus);
        }

        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Təlim yeniləndi. TrainingId: {TrainingId}", id);

        var lessonCount = await _db.TrainingLessons.CountAsync(l => l.TrainingId == id, ct);
        return training.ToDetailDto(seatsTaken, lessonCount, isEnrolled: false, await ExamIdAsync(id, ct));
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var training = await _db.Trainings
            .Include(t => t.SyllabusItems)
            .Include(t => t.Lessons)
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw NotFoundException.For("Təlim", id);

        var enrollmentCount = await _db.Enrollments.CountAsync(e => e.TrainingId == id, ct);

        // Kaskad silmə qeydiyyatları da aparardı, ona görə burada dayanırıq:
        // satılmış təlimi silmək əvəzinə admin onu redaktə etməlidir.
        if (enrollmentCount > 0)
        {
            throw new ConflictException(
                $"Bu təlimə {enrollmentCount} qeydiyyat var, silinə bilməz. Əvəzinə məlumatlarını redaktə edin.");
        }

        // Silinən təlim kiminsə səbətində qalarsa ödəniş mərhələsində 404 verərdi.
        var staleCartItems = await _db.CartItems
            .Where(i => i.ItemType == CatalogItemType.Training && i.ItemId == id)
            .ToListAsync(ct);

        if (staleCartItems.Count > 0)
        {
            _db.CartItems.RemoveRange(staleCartItems);
        }

        _db.Trainings.Remove(training);
        await _db.SaveChangesAsync(ct);
        await DeleteFileQuietlyAsync(training.PosterPath, ct);

        _logger.LogInformation(
            "Təlim silindi. TrainingId: {TrainingId}, Səbətdən silinən sətir: {CartItems}",
            id, staleCartItems.Count);
    }

    public async Task<TrainingDetailDto> SetArchivedAsync(Guid id, bool archived, CancellationToken ct)
    {
        var training = await _db.Trainings
            .Include(t => t.SyllabusItems)
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw NotFoundException.For("Təlim", id);

        // Qaytarılan təlimin posterində keçən dəfənin tarixi qalıb.
        if (training.IsArchived && !archived && training.PosterPath is not null) training.PosterOutdated = true;
        training.IsArchived = archived;

        if (archived)
        {
            // Arxivdəki təlim alınmamalıdır — kiminsə səbətində qalıbsa çıxarılır.
            var staleCartItems = await _db.CartItems
                .Where(i => i.ItemType == CatalogItemType.Training && i.ItemId == id)
                .ToListAsync(ct);
            _db.CartItems.RemoveRange(staleCartItems);
        }

        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Təlim {Action}. TrainingId: {TrainingId}", archived ? "arxivə çıxarıldı" : "arxivdən qaytarıldı", id);

        return await ToDetailAsync(training, ct);
    }

    public async Task<TrainingDetailDto> PublishRecordingAsync(
        Guid id, PublishRecordingRequest request, CancellationToken ct)
    {
        var training = await _db.Trainings
            .Include(t => t.SyllabusItems)
            .Include(t => t.Lessons)
            .FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw NotFoundException.For("Təlim", id);

        // Tarix qalır: kataloqda «keçirilib» yazılır, videoyazı yenə də alınır.
        if (training.PosterPath is not null && (training.IsArchived || training.Format != TrainingFormat.Video))
        {
            training.PosterOutdated = true;
        }

        training.IsArchived = false;
        training.Format = TrainingFormat.Video;
        training.SeatLimit = null;
        training.Price = request.Price ?? training.Price;

        var url = request.VideoUrl.Trim();
        if (training.Lessons.All(l => l.VideoUrl != url))
        {
            _db.TrainingLessons.Add(new TrainingLesson
            {
                TrainingId = training.Id,
                OrderIndex = training.Lessons.Count == 0 ? 0 : training.Lessons.Max(l => l.OrderIndex) + 1,
                Title = "Təlimin videoyazısı",
                VideoUrl = url
            });

            if (DriveVideos.IsDrive(url))
            {
                // Əvvəl yazılanlar videoya pulsuz baxır — Gmail-i hələ yoxdursa istənilir.
                var waiting = await _db.Enrollments
                    .Where(e => e.TrainingId == id && e.DriveEmail == null)
                    .Select(e => e.UserId)
                    .ToListAsync(ct);
                foreach (var userId in waiting) _db.AskDriveEmail(userId, id, training.Name);
            }
        }

        await _db.SaveChangesAsync(ct);
        await RecalculateProgressAsync(id, ct);
        _logger.LogInformation("Təlim videoyazıya çevrildi. TrainingId: {TrainingId}", id);

        return await ToDetailAsync(training, ct);
    }

    public async Task<IReadOnlyList<TrainingEnrollmentDto>> GetEnrollmentsAsync(Guid id, CancellationToken ct)
    {
        if (!await _db.Trainings.AnyAsync(t => t.Id == id, ct))
        {
            throw NotFoundException.For("Təlim", id);
        }

        return await _db.Enrollments
            .AsNoTracking()
            .Where(e => e.TrainingId == id)
            .OrderByDescending(e => e.EnrolledAt)
            .Select(e => new TrainingEnrollmentDto(
                e.Id,
                e.UserId,
                e.User != null ? e.User.FullName : string.Empty,
                e.User != null ? e.User.Email : null,
                e.EnrolledAt,
                e.ProgressPercent,
                e.Status == EnrollmentStatus.Completed,
                e.User != null ? e.User.PhoneNumber : null,
                e.DriveEmail,
                e.DriveGrantedAt))
            .ToListAsync(ct);
    }

    public async Task<AddEnrollmentsResultDto> AddEnrollmentsAsync(
        Guid id, AddEnrollmentsRequest request, CancellationToken ct)
    {
        var training = await _db.Trainings.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct)
            ?? throw NotFoundException.For("Təlim", id);

        var emails = request.Emails
            .Select(e => e.Trim().ToLowerInvariant())
            .Where(e => e.Contains('@'))
            .Distinct()
            .ToList();

        if (emails.Count is 0 or > 300)
        {
            throw new BadRequestException(emails.Count == 0
                ? "Ən azı bir e-poçt yazın."
                : "Bir dəfəyə ən çox 300 e-poçt əlavə edin.");
        }

        var keys = emails.Select(e => e.ToUpperInvariant()).ToList();
        var users = await _db.Users.AsNoTracking()
            .Where(u => keys.Contains(u.NormalizedEmail!))
            .Select(u => new { u.Id, u.NormalizedEmail })
            .ToListAsync(ct);
        var userIds = users.Select(u => u.Id).ToList();
        var enrolled = await _db.Enrollments
            .Where(e => e.TrainingId == id && userIds.Contains(e.UserId))
            .Select(e => e.UserId)
            .ToListAsync(ct);
        var driveVideos = await _db.HasDriveVideosAsync(id, ct);
        var roles = await (from ur in _db.UserRoles
                           join r in _db.Roles on ur.RoleId equals r.Id
                           where userIds.Contains(ur.UserId)
                           select new { ur.UserId, r.Name }).ToListAsync(ct);
        var pupils = roles.GroupBy(r => r.UserId)
            .Where(g => g.Any(r => r.Name == AppRoles.Pupil)
                        && g.All(r => r.Name != AppRoles.Teacher && r.Name != AppRoles.Admin))
            .Select(g => g.Key)
            .ToHashSet();

        var pupilEmails = new List<string>();
        var already = new List<string>();
        var notFound = new List<string>();
        var added = new List<Guid>();

        foreach (var email in emails)
        {
            var user = users.FirstOrDefault(u => u.NormalizedEmail == email.ToUpperInvariant());
            if (user is null)
            {
                notFound.Add(email);
                continue;
            }

            if (enrolled.Contains(user.Id))
            {
                already.Add(email);
                continue;
            }

            if (pupils.Contains(user.Id))
            {
                pupilEmails.Add(email);
                continue;
            }

            added.Add(user.Id);
            _db.Enrollments.Add(new Enrollment { UserId = user.Id, TrainingId = id });
            _db.AddNotification(
                user.Id, NotificationKinds.Folder, "Təlim sizin üçün açıldı",
                $"«{training.Name}» təliminə yazıldınız. Dərslər və yekun imtahan buradadır.",
                $"/telimler/{id}/dersler");
            if (driveVideos) _db.AskDriveEmail(user.Id, id, training.Name);
        }

        // Ödəniş artıq alınıb — səbətdə qalıb ikinci dəfə ödənilməsin.
        _db.CartItems.RemoveRange(await _db.CartItems
            .Where(i => i.ItemType == CatalogItemType.Training && i.ItemId == id
                        && i.Cart!.UserId != null && added.Contains(i.Cart.UserId!.Value))
            .ToListAsync(ct));

        await _db.SaveChangesAsync(ct);
        _logger.LogInformation("Təlimə əl ilə {Count} nəfər yazıldı. TrainingId: {TrainingId}", added.Count, id);

        return new AddEnrollmentsResultDto(added.Count, already, notFound, pupilEmails, await GetEnrollmentsAsync(id, ct));
    }

    public async Task<TrainingLessonsDto> SetDriveEmailAsync(Guid trainingId, string email, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var enrollment = await _db.Enrollments
            .Include(e => e.User)
            .Include(e => e.Training)
            .FirstOrDefaultAsync(e => e.TrainingId == trainingId && e.UserId == userId, ct)
            ?? throw new ForbiddenException("Bu təlimə yazılmamısınız.");

        email = email.Trim().ToLowerInvariant();
        if (enrollment.DriveEmail != email)
        {
            var old = enrollment.DriveGrantedAt is null ? null : enrollment.DriveEmail;
            enrollment.DriveEmail = email;
            enrollment.DriveRequestedAt = DateTime.UtcNow;
            enrollment.DriveGrantedAt = null;
            await _db.SaveChangesAsync(ct);

            await _notifications.NotifyAdminsAsync(
                old is null ? "Video üçün Drive girişi verin" : "Gmail dəyişdi: Drive girişini yeniləyin",
                $"{enrollment.User!.FullName}, {enrollment.User.PhoneNumber ?? "nömrə yoxdur"} — «{enrollment.Training!.Name}»: {email}."
                + (old is null ? string.Empty : $" Köhnə Gmail-i ({old}) Drive-dan çıxarın."),
                TrainingReminderService.Link, ct);
        }

        return await GetLessonsAsync(trainingId, ct);
    }

    public async Task SetDriveAccessAsync(Guid trainingId, Guid enrollmentId, bool granted, CancellationToken ct)
    {
        var enrollment = await _db.Enrollments
            .Include(e => e.Training)
            .FirstOrDefaultAsync(e => e.Id == enrollmentId && e.TrainingId == trainingId, ct)
            ?? throw NotFoundException.For("Qeydiyyat", enrollmentId);

        if (granted && enrollment.DriveEmail is null)
        {
            throw new BadRequestException("Müəllim Gmail-ini hələ yazmayıb.");
        }

        if (granted == enrollment.DriveGrantedAt is not null) return;

        enrollment.DriveGrantedAt = granted ? DateTime.UtcNow : null;
        if (granted)
        {
            _db.AddNotification(
                enrollment.UserId, NotificationKinds.Folder, "Videolar sizin üçün açıldı",
                $"«{enrollment.Training!.Name}» təliminin videolarına baxa bilərsiniz. Google-a {enrollment.DriveEmail} hesabı ilə daxil olun.",
                $"/telimler/{trainingId}/dersler");
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<TrainingCartInterestDto>> GetCartInterestAsync(Guid id, CancellationToken ct) =>
        await _db.CartItems
            .AsNoTracking()
            .Where(i => i.ItemType == CatalogItemType.Training && i.ItemId == id && i.Cart!.User != null)
            .Where(i => !_db.Enrollments.Any(e => e.TrainingId == id && e.UserId == i.Cart!.UserId))
            .OrderByDescending(i => i.AddedAt)
            .Select(i => new TrainingCartInterestDto(
                i.Cart!.User!.Id,
                i.Cart.User.FullName,
                i.Cart.User.Email,
                i.Cart.User.PhoneNumber,
                i.AddedAt))
            .ToListAsync(ct);

    public async Task RemoveEnrollmentAsync(Guid id, Guid enrollmentId, CancellationToken ct)
    {
        var enrollment = await _db.Enrollments
            .FirstOrDefaultAsync(e => e.Id == enrollmentId && e.TrainingId == id, ct)
            ?? throw NotFoundException.For("Qeydiyyat", enrollmentId);

        // Dərs irəliləyişi (LessonCompletion) bazada kaskadla silinir.
        _db.Enrollments.Remove(enrollment);
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Təlim qeydiyyatı silindi. TrainingId: {TrainingId}, EnrollmentId: {EnrollmentId}, UserId: {UserId}",
            id, enrollmentId, enrollment.UserId);
    }

    private void ReplaceSyllabus(Training training, IReadOnlyList<string> texts)
    {
        var items = training.SyllabusItems.ToList();
        _db.TrainingSyllabusItems.RemoveRange(items);

        foreach (var item in items)
        {
            training.SyllabusItems.Remove(item);
        }

        var order = 0;
        foreach (var text in texts.Where(t => !string.IsNullOrWhiteSpace(t)))
        {
            // Id əvvəlcədən dolu olduğu üçün açıq şəkildə DbSet-ə əlavə edilir;
            // yalnız kolleksiyaya atsaq EF onu "Modified" kimi izləyər.
            _db.TrainingSyllabusItems.Add(new TrainingSyllabusItem
            {
                TrainingId = training.Id,
                OrderIndex = order++,
                Text = text.Trim()
            });
        }
    }

    public async Task<IReadOnlyList<MyTrainingDto>> GetMineAsync(CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();

        var enrollments = await _db.Enrollments
            .AsNoTracking()
            .Include(e => e.Training)
            .Where(e => e.UserId == userId)
            .OrderByDescending(e => e.EnrolledAt)
            .Select(e => new
            {
                Enrollment = e,
                CompletedLessons = e.CompletedLessons.Count,
                TotalLessons = e.Training!.Lessons.Count,
                ExamId = _db.Exams.Where(x => x.TrainingId == e.TrainingId).Select(x => (Guid?)x.Id).FirstOrDefault()
            })
            .ToListAsync(ct);

        var trainingIds = enrollments.Select(e => e.Enrollment.TrainingId).ToList();

        // Təlim üzrə verilmiş sertifikatları bir sorğu ilə götürüb yaddaşda uyğunlaşdırırıq.
        var certificates = await _db.Certificates
            .AsNoTracking()
            .Where(c => c.UserId == userId && c.TrainingId != null && trainingIds.Contains(c.TrainingId.Value))
            .ToListAsync(ct);

        var certificateByTraining = certificates
            .GroupBy(c => c.TrainingId!.Value)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.IssuedAt).First().Code);

        return enrollments.Select(x =>
        {
            var e = x.Enrollment;
            return new MyTrainingDto(
                e.Id,
                e.TrainingId,
                e.Training?.Name ?? string.Empty,
                e.Training?.Format ?? TrainingFormat.Online,
                e.Training?.MetaLabel ?? string.Empty,
                e.Training?.DurationHours ?? 0,
                e.ProgressPercent,
                x.CompletedLessons,
                x.TotalLessons,
                e.Status,
                e.EnrolledAt,
                e.CompletedAt,
                certificateByTraining.GetValueOrDefault(e.TrainingId),
                x.ExamId);
        }).ToList();
    }

    public async Task<TrainingLessonsDto> GetLessonsAsync(Guid trainingId, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();

        var training = await _db.Trainings
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == trainingId, ct)
            ?? throw NotFoundException.For("Təlim", trainingId);

        var enrollment = await _db.Enrollments
            .AsNoTracking()
            .Include(e => e.CompletedLessons)
            .FirstOrDefaultAsync(e => e.TrainingId == trainingId && e.UserId == userId, ct);

        // Video linkləri yalnız təlimi almış istifadəçiyə açılır.
        if (enrollment is null && !_currentUser.IsAdmin)
        {
            throw new ForbiddenException("Dərsləri görmək üçün əvvəlcə bu təlimə yazılmalısınız.");
        }

        var lessons = await _db.TrainingLessons
            .AsNoTracking()
            .Where(l => l.TrainingId == trainingId)
            .OrderBy(l => l.OrderIndex)
            .ToListAsync(ct);

        var completedAtByLesson = enrollment?.CompletedLessons
            .ToDictionary(c => c.LessonId, c => c.CompletedAt) ?? new Dictionary<Guid, DateTime>();

        // Drive linki yalnız admin həmin Gmail ilə paylaşandan sonra görünür.
        var hasDrive = lessons.Any(l => DriveVideos.IsDrive(l.VideoUrl));
        var driveOpen = enrollment is null || enrollment.DriveGrantedAt is not null;

        var lessonDtos = lessons.Select(l => new TrainingLessonDto(
            l.Id,
            l.OrderIndex,
            l.Title,
            l.Description,
            driveOpen || !DriveVideos.IsDrive(l.VideoUrl) ? l.VideoUrl : null,
            l.DurationMinutes,
            completedAtByLesson.ContainsKey(l.Id),
            completedAtByLesson.TryGetValue(l.Id, out var at) ? at : null)).ToList();

        var certificateCode = await GetCertificateCodeAsync(userId, trainingId, ct);

        return new TrainingLessonsDto(
            training.Id,
            training.Name,
            lessonDtos,
            completedAtByLesson.Count,
            lessons.Count,
            enrollment?.ProgressPercent ?? 0,
            enrollment?.Status ?? EnrollmentStatus.InProgress,
            certificateCode,
            await LoadExamAsync(training, userId, completedAtByLesson.Count, lessons.Count, ct),
            hasDrive && enrollment is not null
                ? new TrainingDriveDto(enrollment.DriveEmail, enrollment.DriveGrantedAt is not null)
                : null);
    }

    private async Task<TrainingExamDto?> LoadExamAsync(
        Training training, Guid userId, int completedLessons, int totalLessons, CancellationToken ct)
    {
        var exam = await _db.Exams
            .AsNoTracking()
            .Where(e => e.TrainingId == training.Id)
            .Select(e => new
            {
                e.Id,
                e.DurationMinutes,
                e.PassPercent,
                QuestionCount = e.Sections.SelectMany(s => s.Questions).Count(),
                Attempt = e.Attempts.FirstOrDefault(a => a.UserId == userId)
            })
            .FirstOrDefaultAsync(ct);

        if (exam is null) return null;

        var retryAt = exam.Attempt is null ? null : TrainingExamRules.RetryAt(exam.Attempt);
        var inProgress = exam.Attempt is { Status: ExamAttemptStatus.InProgress } && retryAt is null;

        return new TrainingExamDto(
            exam.Id,
            exam.QuestionCount,
            exam.DurationMinutes,
            exam.PassPercent,
            TrainingExamRules.LockedReason(training, completedLessons, totalLessons),
            exam.Attempt?.Id,
            inProgress,
            exam.Attempt?.Passed ?? false,
            inProgress ? null : exam.Attempt?.ScorePercent,
            retryAt);
    }

    public async Task<LessonProgressDto> SetLessonCompletionAsync(
        Guid trainingId, Guid lessonId, bool isCompleted, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();

        var enrollment = await _db.Enrollments
            .Include(e => e.CompletedLessons)
            .FirstOrDefaultAsync(e => e.TrainingId == trainingId && e.UserId == userId, ct)
            ?? throw new ForbiddenException("Bu təlimə yazılmamısınız.");

        var lesson = await _db.TrainingLessons
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.Id == lessonId && l.TrainingId == trainingId, ct)
            ?? throw NotFoundException.For("Dərs", lessonId);

        var existing = enrollment.CompletedLessons.FirstOrDefault(c => c.LessonId == lesson.Id);

        if (isCompleted && existing is null)
        {
            // Açıq Add lazımdır: Id əvvəlcədən doldurulduğu üçün yalnız naviqasiya
            // kolleksiyası EF-ə bunu "Modified" kimi göstərər.
            _db.LessonCompletions.Add(new LessonCompletion
            {
                EnrollmentId = enrollment.Id,
                LessonId = lesson.Id,
                CompletedAt = DateTime.UtcNow
            });
        }
        else if (!isCompleted && existing is not null)
        {
            _db.LessonCompletions.Remove(existing);
            enrollment.CompletedLessons.Remove(existing);
        }

        var totalLessons = await _db.TrainingLessons.CountAsync(l => l.TrainingId == trainingId, ct);

        // Add çağırışı relationship fixup ilə CompletedLessons-u artıq yeniləyir,
        // silmə isə yuxarıda əl ilə edilir - ona görə sayı birbaşa kolleksiyadan götürürük.
        // Əl ilə +1 etsək eyni dərs iki dəfə sayılar.
        var completedCount = Math.Clamp(enrollment.CompletedLessons.Count, 0, totalLessons);

        enrollment.ProgressPercent = totalLessons == 0
            ? 0
            : (int)Math.Round(completedCount * 100d / totalLessons, MidpointRounding.AwayFromZero);

        var justCompleted = totalLessons > 0
                            && completedCount == totalLessons
                            && enrollment.Status != EnrollmentStatus.Completed;

        if (justCompleted)
        {
            enrollment.Status = EnrollmentStatus.Completed;
            enrollment.CompletedAt = DateTime.UtcNow;
        }
        else if (completedCount < totalLessons)
        {
            enrollment.Status = EnrollmentStatus.InProgress;
            enrollment.CompletedAt = null;
        }

        await _db.SaveChangesAsync(ct);

        string? certificateCode = null;
        if (enrollment.Status == EnrollmentStatus.Completed
            && await _db.Exams.AnyAsync(e => e.TrainingId == trainingId, ct))
        {
            // Yekun imtahanı olan təlimdə sertifikatı dərslər yox, imtahan verir.
            certificateCode = await GetCertificateCodeAsync(userId, trainingId, ct);
        }
        else if (enrollment.Status == EnrollmentStatus.Completed)
        {
            // İdempotentdir: təkrar çağırışda mövcud sertifikat qaytarılır.
            var certificate = await _certificates.IssueForTrainingCompletionAsync(enrollment.Id, ct);
            certificateCode = certificate.Code;

            if (justCompleted)
            {
                _logger.LogInformation(
                    "Təlim tamamlandı. EnrollmentId: {EnrollmentId}, TrainingId: {TrainingId}",
                    enrollment.Id, trainingId);
            }
        }

        return new LessonProgressDto(
            trainingId,
            lessonId,
            isCompleted,
            completedCount,
            totalLessons,
            enrollment.ProgressPercent,
            enrollment.Status,
            certificateCode);
    }

    public async Task<TrainingLessonsDto> SaveLessonsAsync(
        Guid trainingId, SaveTrainingLessonsRequest request, CancellationToken ct)
    {
        var training = await _db.Trainings
            .Include(t => t.Lessons)
            .FirstOrDefaultAsync(t => t.Id == trainingId, ct)
            ?? throw NotFoundException.For("Təlim", trainingId);

        if (string.Equals(request.Mode, ReplaceMode, StringComparison.OrdinalIgnoreCase))
        {
            var kept = request.Lessons.Select(l => l.Id).OfType<Guid>().ToHashSet();
            foreach (var removed in training.Lessons.Where(l => !kept.Contains(l.Id)).ToList())
            {
                _db.TrainingLessons.Remove(removed);
                training.Lessons.Remove(removed);
            }
        }

        var nextIndex = training.Lessons.Count == 0 ? 0 : training.Lessons.Max(l => l.OrderIndex) + 1;

        foreach (var lesson in request.Lessons)
        {
            // Mövcud dərs yerində yenilənir — baxanların «Tamamladım» işarəsi itmir.
            if (training.Lessons.FirstOrDefault(l => l.Id == lesson.Id) is { } existing)
            {
                existing.OrderIndex = nextIndex++;
                existing.Title = lesson.Title.Trim();
                existing.Description = lesson.Description.Trim();
                existing.VideoUrl = string.IsNullOrWhiteSpace(lesson.VideoUrl) ? null : lesson.VideoUrl.Trim();
                existing.DurationMinutes = lesson.DurationMinutes;
                continue;
            }

            _db.TrainingLessons.Add(new TrainingLesson
            {
                TrainingId = training.Id,
                OrderIndex = nextIndex++,
                Title = lesson.Title.Trim(),
                Description = lesson.Description.Trim(),
                VideoUrl = string.IsNullOrWhiteSpace(lesson.VideoUrl) ? null : lesson.VideoUrl.Trim(),
                DurationMinutes = lesson.DurationMinutes
            });
        }

        await _db.SaveChangesAsync(ct);

        // Dərs sayı dəyişdi - mövcud enrollment-lərin faizi yenidən hesablanmalıdır.
        await RecalculateProgressAsync(trainingId, ct);

        return await GetLessonsAsync(trainingId, ct);
    }

    /// <summary>
    /// Dərs sayı dəyişəndə bütün yazılmış istifadəçilərin faizini yenidən hesablayır ki,
    /// köhnə faizlər (məs. 100%) yeni dərslərdən sonra səhv qalmasın.
    /// </summary>
    private async Task RecalculateProgressAsync(Guid trainingId, CancellationToken ct)
    {
        var totalLessons = await _db.TrainingLessons.CountAsync(l => l.TrainingId == trainingId, ct);

        var enrollments = await _db.Enrollments
            .Include(e => e.CompletedLessons)
            .Where(e => e.TrainingId == trainingId)
            // Sertifikatını almış adam sonradan əlavə olunan videoya görə «davam edir» vəziyyətinə qayıtmasın.
            .Where(e => !_db.Certificates.Any(c => c.TrainingId == trainingId && c.UserId == e.UserId))
            .ToListAsync(ct);

        foreach (var enrollment in enrollments)
        {
            var completed = enrollment.CompletedLessons.Count;

            enrollment.ProgressPercent = totalLessons == 0
                ? 0
                : (int)Math.Round(completed * 100d / totalLessons, MidpointRounding.AwayFromZero);

            if (totalLessons > 0 && completed >= totalLessons)
            {
                enrollment.Status = EnrollmentStatus.Completed;
                enrollment.CompletedAt ??= DateTime.UtcNow;
            }
            else
            {
                enrollment.Status = EnrollmentStatus.InProgress;
                enrollment.CompletedAt = null;
            }
        }

        if (enrollments.Count > 0)
        {
            await _db.SaveChangesAsync(ct);
        }
    }

    private async Task<string?> GetCertificateCodeAsync(Guid userId, Guid trainingId, CancellationToken ct) =>
        await _db.Certificates
            .AsNoTracking()
            .Where(c => c.UserId == userId && c.TrainingId == trainingId)
            .OrderByDescending(c => c.IssuedAt)
            .Select(c => c.Code)
            .FirstOrDefaultAsync(ct);
}
