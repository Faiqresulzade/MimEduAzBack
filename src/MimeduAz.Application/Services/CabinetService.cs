using Microsoft.EntityFrameworkCore;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Contracts.Cabinets;
using MimeduAz.Contracts.Exams;
using MimeduAz.Domain.Constants;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

/// <summary>Hazırlıq qruplarının kabineti. İdarəetmə əməliyyatları controller-də yalnız Admin üçündür.</summary>
public interface ICabinetService
{
    Task<IReadOnlyList<CabinetSummaryDto>> GetMineAsync(CancellationToken ct);
    Task<CabinetDto> GetAsync(Guid id, CancellationToken ct);

    Task<CabinetDto> CreateAsync(SaveCabinetRequest request, CancellationToken ct);
    Task<CabinetDto> UpdateAsync(Guid id, SaveCabinetRequest request, CancellationToken ct);
    Task<CabinetDto> SaveLessonsAsync(Guid id, SaveCabinetLessonsRequest request, CancellationToken ct);

    /// <summary>Sınağı yaradıb dərsə bağlayır. Kataloqa və moderasiyaya düşmür.</summary>
    Task<CabinetDto> SetExamAsync(Guid id, Guid lessonId, CreateExamRequest request, CancellationToken ct);

    /// <summary>Sınağı dərsdən çıxarıb silir ki, yerinə başqası qoyulsun. İştirakçı yazıbsa olmaz.</summary>
    Task<CabinetDto> RemoveExamAsync(Guid id, Guid lessonId, CancellationToken ct);

    Task<IReadOnlyList<CabinetMemberDto>> GetMembersAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<CabinetMemberDto>> AddMemberAsync(Guid id, string email, CancellationToken ct);
    Task RemoveMemberAsync(Guid id, Guid memberId, CancellationToken ct);
}

public static class CabinetRules
{
    /// <summary>Sınaq dərsin ilk dəqiqələrində yazılır: 10 dəqiqə əvvəl açılır, buraxanlar üçün sonra da açıq qalır.</summary>
    public static readonly TimeSpan ExamLead = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan MeetLead = TimeSpan.FromHours(1);
    /// <summary>Dərs uzana bilər — link bir az artıq görünür.</summary>
    private static readonly TimeSpan MeetTail = TimeSpan.FromHours(1);

    public static DateTime? ExamOpensAt(CabinetLesson lesson) => lesson.StartsAt - ExamLead;

    public static bool ExamOpen(CabinetLesson lesson, DateTime now) => ExamOpensAt(lesson) <= now;

    public static bool IsPast(CabinetLesson lesson, DateTime now) =>
        lesson.StartsAt is { } start && now > start.AddMinutes(lesson.DurationMinutes) + MeetTail;

    public static bool IsLive(CabinetLesson lesson, DateTime now) =>
        lesson.StartsAt is { } start && now >= start - MeetLead && !IsPast(lesson, now);

    public static Task<CabinetLesson?> CabinetLessonOfAsync(
        this IApplicationDbContext db, Guid examId, CancellationToken ct) =>
        db.CabinetLessons.AsNoTracking().Include(l => l.Group).FirstOrDefaultAsync(l => l.ExamId == examId, ct);

    public static Task<bool> IsInCabinetAsync(
        this IApplicationDbContext db, CabinetLesson lesson, Guid? userId, CancellationToken ct) =>
        db.CabinetMembers.AnyAsync(m => m.GroupId == lesson.GroupId && m.UserId == userId && m.Group!.IsOpen, ct);
}

public sealed class CabinetService : ICabinetService
{
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IExamService _exams;

    public CabinetService(IApplicationDbContext db, ICurrentUserService currentUser, IExamService exams)
    {
        _db = db;
        _currentUser = currentUser;
        _exams = exams;
    }

    public async Task<IReadOnlyList<CabinetSummaryDto>> GetMineAsync(CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var all = _currentUser.IsAdmin;
        return await _db.CabinetGroups
            .AsNoTracking()
            .Where(g => all || (g.IsOpen && g.Members.Any(m => m.UserId == userId)))
            .OrderByDescending(g => g.CreatedAt)
            .Select(g => new CabinetSummaryDto(g.Id, g.Name, g.IsOpen, g.Lessons.Count, all ? g.Members.Count : 0))
            .ToListAsync(ct);
    }

    public async Task<CabinetDto> GetAsync(Guid id, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var isAdmin = _currentUser.IsAdmin;

        var group = await _db.CabinetGroups
            .AsNoTracking()
            .Include(g => g.Lessons)
            .FirstOrDefaultAsync(
                g => g.Id == id && (isAdmin || (g.IsOpen && g.Members.Any(m => m.UserId == userId))), ct)
            ?? throw NotFoundException.For("Kabinet", id);

        var examIds = group.Lessons.Select(l => l.ExamId).OfType<Guid>().ToList();
        var exams = await _db.Exams
            .AsNoTracking()
            .Where(e => examIds.Contains(e.Id))
            .Select(e => new
            {
                e.Id,
                e.DurationMinutes,
                QuestionCount = e.Sections.SelectMany(s => s.Questions).Count(),
                Attempt = e.Attempts.Where(a => a.UserId == userId)
                    .Select(a => new { a.Id, a.Status, a.ScorePercent, a.PendingCount, a.ExpiresAt })
                    .FirstOrDefault()
            })
            .ToDictionaryAsync(e => e.Id, ct);

        var now = DateTime.UtcNow;
        var lessons = group.Lessons.OrderBy(l => l.OrderIndex).Select(l =>
        {
            CabinetExamDto? examDto = null;
            if (l.ExamId is { } examId && exams.TryGetValue(examId, out var exam))
            {
                var attempt = exam.Attempt;
                // Yarımçıq qalıb vaxtı keçmiş cəhd də «vaxtı bitib» sayılır.
                ExamAttemptStatus? status = attempt is { Status: ExamAttemptStatus.InProgress } && attempt.ExpiresAt < now
                    ? ExamAttemptStatus.Expired
                    : attempt?.Status;
                examDto = new CabinetExamDto(
                    examId, exam.QuestionCount, exam.DurationMinutes, CabinetRules.ExamOpensAt(l),
                    isAdmin || CabinetRules.ExamOpen(l, now), attempt?.Id, status,
                    status == ExamAttemptStatus.Submitted ? attempt!.ScorePercent : null, attempt?.PendingCount ?? 0);
            }

            return new CabinetLessonDto(
                l.Id, l.OrderIndex, l.Subject, l.Title, l.StartsAt, l.DurationMinutes, l.VideoUrl,
                CabinetRules.IsLive(l, now), CabinetRules.IsPast(l, now), examDto);
        }).ToList();

        return new CabinetDto(
            group.Id, group.Name, group.IsOpen,
            isAdmin || lessons.Any(l => l.IsLive) ? group.MeetUrl : null, lessons);
    }

    public async Task<CabinetDto> CreateAsync(SaveCabinetRequest request, CancellationToken ct)
    {
        var group = new CabinetGroup();
        Apply(group, request);
        _db.CabinetGroups.Add(group);
        await _db.SaveChangesAsync(ct);
        return await GetAsync(group.Id, ct);
    }

    public async Task<CabinetDto> UpdateAsync(Guid id, SaveCabinetRequest request, CancellationToken ct)
    {
        var group = await _db.CabinetGroups.Include(g => g.Members).FirstOrDefaultAsync(g => g.Id == id, ct)
            ?? throw NotFoundException.For("Kabinet", id);

        var opened = request.IsOpen && !group.IsOpen;
        Apply(group, request);
        if (opened)
        {
            foreach (var member in group.Members) Notify(member.UserId, group);
        }

        await _db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<CabinetDto> SaveLessonsAsync(Guid id, SaveCabinetLessonsRequest request, CancellationToken ct)
    {
        var group = await _db.CabinetGroups.Include(g => g.Lessons).FirstOrDefaultAsync(g => g.Id == id, ct)
            ?? throw NotFoundException.For("Kabinet", id);

        if (request.Lessons.Count > 200) throw new ValidationFailedException("lessons", "Dərs sayı çoxdur.");

        var kept = request.Lessons.Select(l => l.Id).OfType<Guid>().ToHashSet();
        foreach (var removed in group.Lessons.Where(l => !kept.Contains(l.Id)).ToList())
        {
            // Dərs silinəndə bağlı sınaq sahibsiz qalardı, nəticələr də kabinetdən itərdi.
            if (removed.ExamId is not null)
            {
                throw new ConflictException($"«{removed.Title}» dərsinin sınağı var, onu silmək olmaz.");
            }

            _db.CabinetLessons.Remove(removed);
        }

        var index = 0;
        foreach (var item in request.Lessons)
        {
            var lesson = group.Lessons.FirstOrDefault(l => l.Id == item.Id);
            if (lesson is null)
            {
                lesson = new CabinetLesson { GroupId = id };
                _db.CabinetLessons.Add(lesson);
            }

            lesson.OrderIndex = index++;
            lesson.Subject = Text(item.Subject, 100, "Fənni yazın.");
            lesson.Title = Text(item.Title, 200, "Dərsin mövzusunu yazın.");
            lesson.StartsAt = item.StartsAt?.ToUniversalTime();
            lesson.DurationMinutes = Math.Clamp(item.DurationMinutes, 15, 600);
            lesson.VideoUrl = Url(item.VideoUrl, 1000);
        }

        await _db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<CabinetDto> SetExamAsync(Guid id, Guid lessonId, CreateExamRequest request, CancellationToken ct)
    {
        var lesson = await _db.CabinetLessons.FirstOrDefaultAsync(l => l.Id == lessonId && l.GroupId == id, ct)
            ?? throw NotFoundException.For("Dərs", lessonId);

        if (lesson.ExamId is not null)
        {
            throw new ConflictException("Bu dərsin sınağı artıq var. Əvvəlcə «Sınağı çıxar» basın.");
        }

        request.IsPrivate = true;
        request.IsPaid = false;
        request.TrainingId = null;

        var created = await _exams.CreateAsync(request, ct);
        var exam = await _db.Exams.FirstAsync(e => e.Id == created.Id, ct);
        // Admin özü qoyur — moderasiya gözləmir.
        exam.Status = ExamStatus.Approved;
        exam.ApprovedAt = DateTime.UtcNow;
        lesson.ExamId = exam.Id;
        await _db.SaveChangesAsync(ct);

        return await GetAsync(id, ct);
    }

    public async Task<CabinetDto> RemoveExamAsync(Guid id, Guid lessonId, CancellationToken ct)
    {
        var lesson = await _db.CabinetLessons.FirstOrDefaultAsync(l => l.Id == lessonId && l.GroupId == id, ct)
            ?? throw NotFoundException.For("Dərs", lessonId);
        if (lesson.ExamId is not { } examId) return await GetAsync(id, ct);

        // Adminin öz yoxlama cəhdləri silinə bilər, başqasının nəticəsi yox.
        var userId = _currentUser.RequireUserId();
        var attempts = await _db.ExamAttempts.Where(a => a.ExamId == examId).ToListAsync(ct);
        var others = attempts.Count(a => a.UserId != userId);
        if (others > 0)
        {
            throw new ConflictException($"Bu sınağı {others} nəfər yazıb, çıxarsanız nəticələri itər.");
        }

        _db.ExamAttempts.RemoveRange(attempts);
        lesson.ExamId = null;
        await _db.SaveChangesAsync(ct);
        await _exams.DeleteAsync(examId, force: true, ct);
        return await GetAsync(id, ct);
    }

    public async Task<IReadOnlyList<CabinetMemberDto>> GetMembersAsync(Guid id, CancellationToken ct)
    {
        var members = await _db.CabinetMembers
            .AsNoTracking()
            .Where(m => m.GroupId == id)
            .OrderBy(m => m.User!.FullName)
            .Select(m => new { m.Id, m.UserId, m.User!.FullName, m.User.Email, m.User.PhoneNumber })
            .ToListAsync(ct);

        var lessonByExam = await _db.CabinetLessons
            .AsNoTracking()
            .Where(l => l.GroupId == id && l.ExamId != null)
            .ToDictionaryAsync(l => l.ExamId!.Value, l => l.Id, ct);

        var examIds = lessonByExam.Keys.ToList();
        var userIds = members.Select(m => m.UserId).ToList();
        var attempts = (await _db.ExamAttempts
                .AsNoTracking()
                .Where(a => examIds.Contains(a.ExamId) && userIds.Contains(a.UserId))
                .Select(a => new { a.Id, a.UserId, a.ExamId, a.Status, a.ScorePercent, a.PendingCount })
                .ToListAsync(ct))
            .ToLookup(a => a.UserId);

        return members.Select(m => new CabinetMemberDto(
            m.Id, m.UserId, m.FullName, m.Email, m.PhoneNumber,
            attempts[m.UserId]
                .Select(a => new CabinetScoreDto(lessonByExam[a.ExamId], a.Id, a.Status, a.ScorePercent, a.PendingCount))
                .ToList())).ToList();
    }

    public async Task<IReadOnlyList<CabinetMemberDto>> AddMemberAsync(Guid id, string email, CancellationToken ct)
    {
        var group = await _db.CabinetGroups.FirstOrDefaultAsync(g => g.Id == id, ct)
            ?? throw NotFoundException.For("Kabinet", id);

        var normalized = email.Trim().ToUpperInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, ct)
            ?? throw new BadRequestException("Bu e-poçtla saytda hesab yoxdur. İştirakçı əvvəlcə qeydiyyatdan keçsin.");

        if (!await _db.CabinetMembers.AnyAsync(m => m.GroupId == id && m.UserId == user.Id, ct))
        {
            _db.CabinetMembers.Add(new CabinetMember { GroupId = id, UserId = user.Id });
            if (group.IsOpen) Notify(user.Id, group);
            await _db.SaveChangesAsync(ct);
        }

        return await GetMembersAsync(id, ct);
    }

    public async Task RemoveMemberAsync(Guid id, Guid memberId, CancellationToken ct)
    {
        var member = await _db.CabinetMembers.FirstOrDefaultAsync(m => m.Id == memberId && m.GroupId == id, ct)
            ?? throw NotFoundException.For("İştirakçı", memberId);
        // Sınaq nəticələri qalır: yenidən əlavə olunsa görünəcək.
        _db.CabinetMembers.Remove(member);
        await _db.SaveChangesAsync(ct);
    }

    private void Notify(Guid userId, CabinetGroup group) =>
        _db.AddNotification(
            userId, NotificationKinds.Exam, "Kabinetiniz açıldı",
            $"«{group.Name}»: dərs cədvəli, bölmə sınaqları və nəticələriniz burada.", $"/kabinet/{group.Id}");

    private static void Apply(CabinetGroup group, SaveCabinetRequest request)
    {
        group.Name = Text(request.Name, 200, "Qrupun adını yazın.");
        group.IsOpen = request.IsOpen;
        group.MeetUrl = Url(request.MeetUrl, 500);
    }

    private static string Text(string? value, int max, string error)
    {
        value = value?.Trim();
        if (string.IsNullOrEmpty(value)) throw new ValidationFailedException("text", error);
        if (value.Length > max) throw new ValidationFailedException("text", $"Mətn {max} simvoldan uzun ola bilməz.");
        return value;
    }

    private static string? Url(string? value, int max)
    {
        value = value?.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        if (value.Length > max || !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ValidationFailedException("url", "Link https:// ilə başlamalıdır.");
        }

        return value;
    }
}
