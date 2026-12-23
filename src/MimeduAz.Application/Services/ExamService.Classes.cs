using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Contracts.Exams;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

/// <summary>Müəllimin nəticələri və sinif kodu ilə (hesabsız) işlənən sınaqlar.</summary>
public sealed partial class ExamService
{
    /// <summary>Oxşar görünən simvollar (0/O, 1/I/L) yoxdur — uşaq lövhədən köçürür.</summary>
    private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const int CodeLength = 6;
    private const int MaxClassesPerExam = 50;
    private const int MaxAttemptsPerClass = 300;

    // ------------------------------------------------------------ Müəllim

    public async Task<ExamContentDto> GetContentAsync(Guid id, CancellationToken ct)
    {
        var exam = await LoadWithContentAsync(id, tracking: false, ct);
        RequireOwnership(exam);

        return new ExamContentDto(
            exam.Id,
            exam.Name,
            exam.Description,
            exam.Subject,
            exam.Grade,
            exam.DurationMinutes,
            exam.PassPercent,
            exam.IsPaid,
            exam.Price,
            exam.IsPrivate,
            exam.Status,
            exam.RejectionReason,
            await CountAttemptsAsync(id, ct),
            exam.Sections
                .OrderBy(s => s.OrderIndex)
                .Select(s => new ExamContentSectionDto(
                    s.Subject,
                    s.Questions
                        .OrderBy(q => q.OrderIndex)
                        .Select(q => new ExamContentQuestionDto(
                            q.QuestionText, q.ImagePath, ImageUrl(q), q.Options, q.CorrectOptionIndex,
                            q.Kind, q.CorrectAnswer, q.AnswerHint, q.OrderMatters, q.Points, q.Passage))
                        .ToList(),
                    s.DimMax,
                    s.IsGraduation))
                .ToList(),
            exam.TrainingId);
    }

    public async Task<ExamResultsDto> GetResultsAsync(Guid id, CancellationToken ct)
    {
        var exam = await LoadWithContentAsync(id, tracking: false, ct);
        await RequireClassAccessAsync(exam, ct);

        var questions = Ordered(exam);
        var classes = await MyClasses(id).AsNoTracking().OrderBy(c => c.CreatedAt).ToListAsync(ct);
        var classNames = classes.ToDictionary(c => c.Id, c => c.Name);

        var classIds = classes.Select(c => c.Id).ToList();
        var guests = await _db.ExamClassAttempts.Include(a => a.Photos)
            .Where(a => classIds.Contains(a.ClassId)).ToListAsync(ct);

        // Vaxtı bitib, amma göndərilməyib (telefon söndü, internet kəsildi) — saxlanmış cavablarla bağlanır.
        var closed = guests.Where(IsOverdue).ToList();
        foreach (var attempt in closed) Grade(attempt, exam, attempt.ExpiresAt);
        if (closed.Count > 0) await SaveAttemptAsync(ct);

        var hasOpen = questions.Any(q => q.Kind != ExamQuestionKind.Closed);
        var hasPoints = questions.Any(q => q.Kind == ExamQuestionKind.Written || q.Points > 1);
        var dimMax = DimMaxOf(exam);
        var rows = guests.Select(a => new ExamResultRowDto(
            a.Id, a.StudentName, a.ClassId, classNames[a.ClassId], a.Status,
            a.ScorePercent, a.CorrectCount, questions.Count,
            IsPassed(a, exam),
            a.StartedAt, a.SubmittedAt, Elapsed(a.StartedAt, a.SubmittedAt),
            questions.Select((q, i) => Mark(q, IndexAt(a, i), TextAt(a, i, q), EarnedAt(a, i, q))).ToList(),
            hasOpen ? questions.Select((q, i) => TextAt(a, i, q) ?? string.Empty).ToList() : null,
            a.PendingCount,
            hasPoints ? questions.Select((q, i) => EarnedAt(a, i, q)).ToList() : null,
            dimMax is null ? null : ScoreOf(a, exam).Points,
            dimMax is null ? 0 : ScoreOf(a, exam).WrongCount)).ToList();

        // Saytdakı hesabı ilə işləyənlər sınağın müəllifinə aiddir, onu sinfinə verən müəllimə yox.
        var accounts = IsAuthorOrAdmin(exam)
            ? await _db.ExamAttempts.AsNoTracking()
                .Include(a => a.User).Include(a => a.Answers).Include(a => a.Photos)
                .Where(a => a.ExamId == id).ToListAsync(ct)
            : new List<ExamAttempt>();

        rows.AddRange(accounts.Select(a =>
        {
            var given = a.Answers.ToDictionary(x => x.QuestionId);
            var overdue = a.Status == ExamAttemptStatus.InProgress && DateTime.UtcNow > a.ExpiresAt + SubmitGrace;
            return new ExamResultRowDto(
                a.Id, a.User?.FullName ?? string.Empty, null, null,
                overdue ? ExamAttemptStatus.Expired : a.Status,
                a.ScorePercent, a.CorrectCount, questions.Count, a.Passed,
                a.StartedAt, a.SubmittedAt, Elapsed(a.StartedAt, a.SubmittedAt),
                questions.Select(q => given.GetValueOrDefault(q.Id) is { } x ? Mark(q, x.SelectedIndex, x.AnswerText, EarnedBy(a, q)) : -1).ToList(),
                hasOpen ? questions.Select(q => given.GetValueOrDefault(q.Id)?.AnswerText ?? string.Empty).ToList() : null,
                a.PendingCount,
                hasPoints ? questions.Select(q => EarnedBy(a, q)).ToList() : null,
                dimMax is null ? null : ScoreOf(a, exam).Points,
                dimMax is null ? 0 : ScoreOf(a, exam).WrongCount);
        }));

        var counts = guests.GroupBy(a => a.ClassId).ToDictionary(g => g.Key, g => g.Count());

        return new ExamResultsDto(
            exam.Id, exam.Name, exam.PassPercent, questions.Count,
            rows.OrderByDescending(r => r.StartedAt).ToList(),
            exam.Sections.OrderBy(s => s.OrderIndex)
                .SelectMany(s => s.Questions.OrderBy(q => q.OrderIndex)
                    .Select(q => new ExamQuestionStatDto(
                        s.Subject, q.QuestionText, ImageUrl(q),
                        q.Kind == ExamQuestionKind.Closed ? q.CorrectOptionIndex : 0, q.Kind, q.CorrectAnswer, q.Points)))
                .ToList(),
            classes.Select(c => ToClassDto(c, counts.GetValueOrDefault(c.Id))).ToList(),
            dimMax,
            IsGraduation(exam));
    }

    public async Task<IReadOnlyList<ExamClassDto>> GetClassesAsync(Guid examId, CancellationToken ct)
    {
        await RequireClassAccessAsync(await LoadExamAsync(examId, ct), ct);

        var rows = await MyClasses(examId).AsNoTracking().OrderBy(c => c.CreatedAt)
            .Select(c => new { Class = c, Count = c.Attempts.Count })
            .ToListAsync(ct);
        return rows.Select(r => ToClassDto(r.Class, r.Count)).ToList();
    }

    public async Task<ExamClassDto> CreateClassAsync(Guid examId, SaveExamClassRequest request, CancellationToken ct)
    {
        var exam = await LoadExamAsync(examId, ct);
        if (!IsAuthorOrAdmin(exam) && !IsShareable(exam))
        {
            throw new ForbiddenException(exam.IsPaid
                ? "Ödənişli sınağı hələlik yalnız müəllifi sinfinə verə bilər."
                : "Bu sınağı sinfə vermək olmaz.");
        }

        if (exam.Status == ExamStatus.Rejected)
        {
            throw new BadRequestException("Rədd edilmiş sınağı sinfə vermək olmaz. Əvvəlcə düzəldin.");
        }

        if (await MyClasses(examId).CountAsync(ct) >= MaxClassesPerExam)
        {
            throw new BadRequestException($"Bir sınaq üçün ən çoxu {MaxClassesPerExam} sinif yaratmaq olar.");
        }

        var entity = new ExamClass
        {
            ExamId = examId,
            OwnerId = _currentUser.RequireUserId(),
            Name = CleanName(request.Name, "Sinfin adını yazın, məsələn: 7b."),
            Code = await NewCodeAsync(ct),
            IsOpen = true,
            ShowAnswers = request.ShowAnswers
        };
        _db.ExamClasses.Add(entity);
        await _db.SaveChangesAsync(ct);

        return ToClassDto(entity, 0);
    }

    public async Task<ExamClassDto> UpdateClassAsync(Guid classId, SaveExamClassRequest request, CancellationToken ct)
    {
        var entity = await LoadClassAsync(classId, ct);
        entity.Name = CleanName(request.Name, "Sinfin adını yazın, məsələn: 7b.");
        entity.IsOpen = request.IsOpen;
        entity.ShowAnswers = request.ShowAnswers;
        await _db.SaveChangesAsync(ct);

        return ToClassDto(entity, await _db.ExamClassAttempts.CountAsync(a => a.ClassId == classId, ct));
    }

    public async Task DeleteClassAsync(Guid classId, CancellationToken ct)
    {
        var entity = await LoadClassAsync(classId, ct);
        var photos = await PhotoPathsAsync(p => p.ClassAttempt!.ClassId == classId, ct);
        _db.ExamClasses.Remove(entity);
        await _db.SaveChangesAsync(ct);
        await DeletePhotoFilesAsync(photos, ct);
    }

    public async Task<ExamResultDto> GetClassAttemptResultAsync(Guid attemptId, CancellationToken ct)
    {
        var (attempt, exam) = await LoadOwnedAttemptAsync(attemptId, ct);

        if (attempt.Status == ExamAttemptStatus.InProgress)
        {
            throw new BadRequestException("Şagird sınağı hələ bitirməyib.");
        }

        return BuildClassResult(exam, attempt);
    }

    public async Task<ExamResultDto> GradeClassAttemptAsync(Guid attemptId, GradeExamRequest request, CancellationToken ct)
    {
        var (attempt, exam) = await LoadOwnedAttemptAsync(attemptId, ct);

        if (attempt.Status == ExamAttemptStatus.InProgress)
        {
            throw new BadRequestException("Şagird sınağı hələ bitirməyib.");
        }

        var questions = Ordered(exam);
        var grades = ReadGrades(request, questions);
        attempt.GivenPoints = questions
            .Select((q, i) => (grades.TryGetValue(q.Id, out var points) ? points : PointsAt(attempt, i)) ?? -1m)
            .ToArray();
        Score(attempt, exam);
        await _db.SaveChangesAsync(ct);

        return BuildClassResult(exam, attempt);
    }

    public async Task DeleteClassAttemptAsync(Guid attemptId, CancellationToken ct)
    {
        var (attempt, _) = await LoadOwnedAttemptAsync(attemptId, ct);
        var photos = attempt.Photos.Select(p => p.Path).ToList();
        _db.ExamClassAttempts.Remove(attempt);
        await _db.SaveChangesAsync(ct);
        await DeletePhotoFilesAsync(photos, ct);
    }

    // ------------------------------------------------------------ Şagird (hesabsız)

    public async Task<ClassExamDto> GetClassExamAsync(string code, CancellationToken ct)
    {
        var (entity, exam) = await LoadByCodeAsync(code, ct);

        return new ClassExamDto(
            entity.Code, exam.Name, exam.Subject, entity.Name,
            (entity.Owner ?? exam.Author)?.FullName ?? string.Empty,
            exam.Sections.Sum(s => s.Questions.Count), exam.DurationMinutes,
            CanStart(entity, exam), DimMaxOf(exam), IsGraduation(exam));
    }

    public async Task<ClassAttemptDto> StartClassExamAsync(string code, StartClassExamRequest request, CancellationToken ct)
    {
        var (entity, exam) = await LoadByCodeAsync(code, ct);

        if (!CanStart(entity, exam))
        {
            throw new ConflictException("Müəllim bu sınağı bağlayıb.");
        }

        var name = CleanName(request.Name, "Adını və soyadını yaz.");
        var key = NameKey(name);

        if (await _db.ExamClassAttempts.AnyAsync(a => a.ClassId == entity.Id && a.NameKey == key, ct))
        {
            throw NameTaken();
        }

        if (await _db.ExamClassAttempts.CountAsync(a => a.ClassId == entity.Id, ct) >= MaxAttemptsPerClass)
        {
            throw new ConflictException("Bu sinifdə yer qalmayıb. Müəlliminə de.");
        }

        var now = DateTime.UtcNow;
        var count = exam.Sections.Sum(s => s.Questions.Count);
        var attempt = new ExamClassAttempt
        {
            ClassId = entity.Id,
            StudentName = name,
            NameKey = key,
            StartedAt = now,
            ExpiresAt = now.AddMinutes(exam.DurationMinutes),
            QuestionCount = count,
            Answers = Enumerable.Repeat(-1, count).ToArray()
        };
        _db.ExamClassAttempts.Add(attempt);

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Eyni ad eyni anda iki cihazdan.
            throw NameTaken();
        }

        attempt.Class = entity;
        return ToAttemptDto(attempt, exam);
    }

    public async Task<ClassAttemptDto> GetClassAttemptAsync(Guid token, CancellationToken ct)
    {
        var (attempt, exam) = await LoadByTokenAsync(token, ct);

        if (IsOverdue(attempt))
        {
            Grade(attempt, exam, attempt.ExpiresAt);
            await SaveAttemptAsync(ct);
        }

        return ToAttemptDto(attempt, exam);
    }

    public async Task SaveClassAnswersAsync(Guid token, SubmitExamRequest request, CancellationToken ct)
    {
        var (attempt, exam) = await LoadByTokenAsync(token, ct);
        if (attempt.Status != ExamAttemptStatus.InProgress || IsOverdue(attempt)) return;

        Collect(attempt, request, Ordered(exam));
        await SaveAttemptAsync(ct);
    }

    public async Task<ClassAttemptDto> SubmitClassAttemptAsync(Guid token, SubmitExamRequest request, CancellationToken ct)
    {
        var (attempt, exam) = await LoadByTokenAsync(token, ct);

        // Təkrar göndəriş (internet kəsilib, düymə iki dəfə basılıb) xəta deyil — nəticə eynidir.
        if (attempt.Status == ExamAttemptStatus.InProgress)
        {
            var questions = Ordered(exam);
            var overdue = IsOverdue(attempt);

            // Vaxt keçibsə yeni cavab qəbul olunmur, vaxtında saxlanmış cavablar qiymətləndirilir.
            if (!overdue) Collect(attempt, request, questions);
            Grade(attempt, exam, overdue ? attempt.ExpiresAt : DateTime.UtcNow);
            if (!await SaveAttemptAsync(ct)) (attempt, exam) = await LoadByTokenAsync(token, ct);
        }

        return ToAttemptDto(attempt, exam);
    }

    // ------------------------------------------------------------ Köməkçilər

    /// <summary>
    /// Status paralellik nişanıdır: gecikmiş aralıq saxlama və ya ikinci göndəriş artıq təhvil
    /// verilmiş cəhdin üstünə yazmır. false — başqa sorğu qabaqlayıb, onun nəticəsi qalır.
    /// </summary>
    private async Task<bool> SaveAttemptAsync(CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException ex)
        {
            foreach (var entry in ex.Entries) await entry.ReloadAsync(ct);
            return false;
        }
    }

    private static void RequireNotPrivate(bool isPrivate)
    {
        if (isPrivate)
        {
            throw new ValidationFailedException("isPaid", "Yalnız sinif üçün olan sınaq ödənişli ola bilməz.");
        }
    }

    private static bool IsOverdue(ExamClassAttempt a) =>
        a.Status == ExamAttemptStatus.InProgress && DateTime.UtcNow > a.ExpiresAt + SubmitGrace;

    private static List<ExamQuestion> Ordered(Exam exam) =>
        exam.Sections.OrderBy(s => s.OrderIndex).SelectMany(s => s.Questions.OrderBy(q => q.OrderIndex)).ToList();

    private static int[] Normalize(int[] answers, int count) =>
        Enumerable.Range(0, count).Select(i => i < answers.Length ? answers[i] : -1).ToArray();

    private static void Collect(ExamClassAttempt attempt, SubmitExamRequest request, List<ExamQuestion> questions)
    {
        var sent = request.Answers.GroupBy(a => a.QuestionId).ToDictionary(g => g.Key, g => g.Last());
        attempt.Answers = questions
            .Select(q => sent.GetValueOrDefault(q.Id)?.SelectedIndex is { } index && index >= 0 && index < q.Options.Count ? index : -1)
            .ToArray();
        attempt.TextAnswers = questions.Any(q => q.Kind != ExamQuestionKind.Closed)
            ? questions
                .Select(q => q.Kind == ExamQuestionKind.Closed
                    ? string.Empty
                    : OpenAnswer.Clean(q.Kind, sent.GetValueOrDefault(q.Id)?.AnswerText) ?? string.Empty)
                .ToArray()
            : null;
    }

    private static int? IndexAt(ExamClassAttempt a, int i) => i < a.Answers.Length && a.Answers[i] >= 0 ? a.Answers[i] : null;

    private static string? TextAt(ExamClassAttempt a, int i, ExamQuestion q) =>
        a.TextAnswers is { } texts && i < texts.Length ? OpenAnswer.Clean(q.Kind, texts[i]) : null;

    private static decimal? PointsAt(ExamClassAttempt a, int i) =>
        a.GivenPoints is { } points && i < points.Length && points[i] >= 0 ? points[i] : null;

    private static decimal? EarnedAt(ExamClassAttempt a, int i, ExamQuestion q) =>
        ExamScore.Earned(q, IndexAt(a, i), TextAt(a, i, q), PointsAt(a, i), a.Photos.Any(p => p.QuestionId == q.Id));

    private static decimal? EarnedBy(ExamAttempt a, ExamQuestion q)
    {
        var answer = a.Answers.FirstOrDefault(x => x.QuestionId == q.Id);
        return ExamScore.Earned(
            q, answer?.SelectedIndex, answer?.AnswerText, answer?.Points, a.Photos.Any(p => p.QuestionId == q.Id));
    }

    private static bool IsPassed(ExamClassAttempt a, Exam exam) =>
        a.Status != ExamAttemptStatus.InProgress && a.PendingCount == 0 && a.ScorePercent >= exam.PassPercent;

    /// <summary>Göndərilən balları yoxlayır: yalnız bu sınağın yazılı sualları, 0-dan sualın balına qədər.</summary>
    private static Dictionary<Guid, decimal?> ReadGrades(GradeExamRequest request, IReadOnlyList<ExamQuestion> questions)
    {
        var written = questions.Where(q => q.Kind == ExamQuestionKind.Written).ToDictionary(q => q.Id);
        var result = new Dictionary<Guid, decimal?>();

        foreach (var grade in request.Grades)
        {
            if (!written.TryGetValue(grade.QuestionId, out var question))
            {
                throw new ValidationFailedException("grades", "Bal yalnız yazılı cavaba verilir.");
            }

            if (grade.Points is { } points && (points < 0 || points > question.Points))
            {
                throw new ValidationFailedException("grades", $"Bal 0 ilə {question.Points} arasında olmalıdır.");
            }

            result[question.Id] = grade.Points is { } value ? Math.Round(value, 2) : null;
        }

        return result;
    }

    /// <summary>Nəticə cədvəlinin işarəsi: qapalıda variantın yeri, açıqda 0 — düz, 1 — səhv və ya natamam, -1 — cavabsız və ya yoxlanmayıb.</summary>
    private static int Mark(ExamQuestion q, int? index, string? text, decimal? earned)
    {
        if (q.Kind == ExamQuestionKind.Closed) return index ?? -1;
        if (earned is null || (text is null && earned == 0)) return -1;
        return earned == q.Points ? 0 : 1;
    }

    private static void Grade(ExamClassAttempt attempt, Exam exam, DateTime submittedAt)
    {
        Score(attempt, exam);
        attempt.QuestionCount = exam.Sections.Sum(s => s.Questions.Count);
        attempt.Status = ExamAttemptStatus.Submitted;
        attempt.SubmittedAt = submittedAt;
    }

    private static ExamScore ScoreOf(ExamClassAttempt a, Exam exam)
    {
        var index = Ordered(exam).Select((q, i) => (q.Id, i)).ToDictionary(x => x.Id, x => x.i);
        return ExamScore.Of(exam, q =>
        {
            var earned = EarnedAt(a, index[q.Id], q);
            return (earned, IsWrong(q, IndexAt(a, index[q.Id]), earned));
        });
    }

    private static ExamScore ScoreOf(ExamAttempt a, Exam exam) => ExamScore.Of(exam, q => Outcome(a, q));

    private static (decimal? Earned, bool Wrong) Outcome(ExamAttempt a, ExamQuestion q)
    {
        var earned = EarnedBy(a, q);
        return (earned, IsWrong(q, a.Answers.FirstOrDefault(x => x.QuestionId == q.Id)?.SelectedIndex, earned));
    }

    /// <summary>DİM-də yalnız səhv seçilən qapalı sual bal aparır; boş buraxılan yox.</summary>
    private static bool IsWrong(ExamQuestion q, int? selected, decimal? earned) =>
        q.Kind == ExamQuestionKind.Closed && selected is not null && earned == 0;

    private static bool IsGraduation(Exam exam) => exam.Sections.Any(s => s.IsGraduation);

    private static int? DimMaxOf(Exam exam) => exam.Sections.Sum(s => s.DimMax ?? 0) is > 0 and var max ? max : null;

    private static void Score(ExamClassAttempt attempt, Exam exam)
    {
        var score = ScoreOf(attempt, exam);
        attempt.CorrectCount = score.CorrectCount;
        attempt.PendingCount = score.PendingCount;
        attempt.ScorePercent = score.Percent;
    }

    private static int Elapsed(DateTime start, DateTime? end) =>
        end is null ? 0 : (int)Math.Max(0, (end.Value - start).TotalSeconds);

    private string? ImageUrl(ExamQuestion q) => q.ImagePath is null ? null : _files.GetPublicUrl(q.ImagePath);

    private static ExamClassDto ToClassDto(ExamClass c, int attempts) =>
        new(c.Id, c.ExamId, c.Name, c.Code, c.IsOpen, c.ShowAnswers, attempts, c.CreatedAt);

    private static ConflictException NameTaken() =>
        new("Bu adla sınağa artıq başlanıb. Adaşınsa, adının yanına atanın adını da yaz. Səhv varsa, müəlliminə de.");

    private static string CleanName(string? raw, string message)
    {
        var name = Regex.Replace(raw ?? string.Empty, @"\s+", " ").Trim();
        if (name.Length < 1) throw new ValidationFailedException("name", message);
        if (name.Length > 60) throw new ValidationFailedException("name", "Ad 60 hərfdən uzun olmasın.");
        return name;
    }

    private static string NameKey(string name)
    {
        var key = name.Replace('İ', 'i').Replace('I', 'ı').ToLowerInvariant();
        return key.Length > 60 ? key[..60] : key;
    }

    private async Task<string> NewCodeAsync(CancellationToken ct)
    {
        while (true)
        {
            var code = RandomNumberGenerator.GetString(CodeAlphabet, CodeLength);
            if (!await _db.ExamClasses.AnyAsync(c => c.Code == code, ct)) return code;
        }
    }

    private async Task<Exam> LoadExamAsync(Guid examId, CancellationToken ct) =>
        await _db.Exams.AsNoTracking().FirstOrDefaultAsync(e => e.Id == examId, ct)
        ?? throw NotFoundException.For("Sınaq", examId);

    private bool IsAuthorOrAdmin(Exam exam) => exam.AuthorId == _currentUser.UserId || _currentUser.IsAdmin;

    /// <summary>Hər müəllimin öz sinfinə verə biləcəyi hazır sınaq: kataloqda olan pulsuz sınaq.</summary>
    private static bool IsShareable(Exam exam) =>
        exam is { Status: ExamStatus.Approved, IsPaid: false, IsPrivate: false, TrainingId: null };

    /// <summary>
    /// Cari müəllimin bu sınaq üzrə sinifləri. Admin də başqasının sinfini görmür —
    /// şagirdlərin nəticəsi yalnız öz müəlliminindir.
    /// </summary>
    private IQueryable<ExamClass> MyClasses(Guid examId)
    {
        var userId = _currentUser.UserId;
        return _db.ExamClasses.Where(c => c.ExamId == examId && userId != null
            && (c.OwnerId == userId || (c.OwnerId == null && c.Exam!.AuthorId == userId)));
    }

    private IQueryable<ExamClass> OtherTeachersClasses(Exam exam) =>
        _db.ExamClasses.Where(c => c.ExamId == exam.Id && c.OwnerId != null && c.OwnerId != exam.AuthorId);

    /// <summary>Müəllif sınağı sonradan dəyişsə də, onu sinfinə vermiş müəllim nəticələrini görür.</summary>
    private async Task RequireClassAccessAsync(Exam exam, CancellationToken ct)
    {
        if (IsAuthorOrAdmin(exam) || IsShareable(exam) || await MyClasses(exam.Id).AnyAsync(ct)) return;
        throw new ForbiddenException("Bu sınağı yalnız müəllifi və ya admin idarə edə bilər.");
    }

    private void RequireClassOwner(ExamClass entity)
    {
        if ((entity.OwnerId ?? entity.Exam!.AuthorId) != _currentUser.UserId)
        {
            throw new ForbiddenException("Bu sinif başqa müəllimindir.");
        }
    }

    /// <summary>Başqasının sınağı yenidən moderasiyaya düşübsə, təsdiqlənənə qədər yeni şagird başlamır.</summary>
    private static bool CanStart(ExamClass entity, Exam exam) =>
        entity.IsOpen && (entity.OwnerId is null || entity.OwnerId == exam.AuthorId
            ? exam.Status != ExamStatus.Rejected
            : exam.Status == ExamStatus.Approved);

    private async Task<ExamClass> LoadClassAsync(Guid classId, CancellationToken ct)
    {
        var entity = await _db.ExamClasses.Include(c => c.Exam).FirstOrDefaultAsync(c => c.Id == classId, ct)
                     ?? throw NotFoundException.For("Sinif", classId);
        RequireClassOwner(entity);
        return entity;
    }

    private async Task<(ExamClassAttempt, Exam)> LoadOwnedAttemptAsync(Guid attemptId, CancellationToken ct)
    {
        var attempt = await _db.ExamClassAttempts.Include(a => a.Photos).Include(a => a.Class).ThenInclude(c => c!.Exam)
                          .FirstOrDefaultAsync(a => a.Id == attemptId, ct)
                      ?? throw NotFoundException.For("Sınaq cəhdi", attemptId);
        RequireClassOwner(attempt.Class!);
        var exam = await LoadWithContentAsync(attempt.Class!.ExamId, tracking: false, ct);
        return (attempt, exam);
    }

    private async Task<(ExamClass, Exam)> LoadByCodeAsync(string code, CancellationToken ct)
    {
        var clean = (code ?? string.Empty).Trim().ToUpperInvariant();
        var entity = await _db.ExamClasses.AsNoTracking().Include(c => c.Owner).FirstOrDefaultAsync(c => c.Code == clean, ct)
                     ?? throw new NotFoundException("Belə sinif kodu yoxdur. Kodu müəlliminlə yoxla.");
        return (entity, await LoadWithContentAsync(entity.ExamId, tracking: false, ct));
    }

    private async Task<(ExamClassAttempt, Exam)> LoadByTokenAsync(Guid token, CancellationToken ct)
    {
        var attempt = await _db.ExamClassAttempts.Include(a => a.Photos).Include(a => a.Class).FirstOrDefaultAsync(a => a.Token == token, ct)
                      ?? throw new NotFoundException("Bu sınaq cəhdi tapılmadı.");
        return (attempt, await LoadWithContentAsync(attempt.Class!.ExamId, tracking: false, ct));
    }

    private ClassAttemptDto ToAttemptDto(ExamClassAttempt attempt, Exam exam)
    {
        var entity = attempt.Class!;
        var running = attempt.Status == ExamAttemptStatus.InProgress;
        var questions = Ordered(exam);
        var answers = Normalize(attempt.Answers, questions.Count);

        return new ClassAttemptDto(
            attempt.Token,
            attempt.StudentName,
            entity.Name,
            running ? BuildRun(exam, AsExamAttempt(exam, attempt)) : null,
            running
                ? questions.Select((q, i) => (q.Id, Index: answers[i])).Where(x => x.Index >= 0)
                    .ToDictionary(x => x.Id, x => x.Index)
                : new Dictionary<Guid, int>(),
            running
                ? null
                : new ClassFinishDto(
                    attempt.ScorePercent, attempt.CorrectCount, attempt.QuestionCount,
                    entity.ShowAnswers ? BuildClassResult(exam, attempt) : null,
                    attempt.PendingCount,
                    DimMaxOf(exam) is null ? null : ScoreOf(attempt, exam).Points,
                    DimMaxOf(exam),
                    DimMaxOf(exam) is null ? 0 : ScoreOf(attempt, exam).WrongCount,
                    IsGraduation(exam)),
            running
                ? questions.Select((q, i) => (q.Id, Text: TextAt(attempt, i, q))).Where(x => x.Text is not null)
                    .ToDictionary(x => x.Id, x => x.Text!)
                : new Dictionary<Guid, string>());
    }

    private ExamResultDto BuildClassResult(Exam exam, ExamClassAttempt attempt) =>
        BuildResult(exam, AsExamAttempt(exam, attempt), certificateCode: null);

    /// <summary>Hesabla işləyənlə eyni ekran qurulsun deyə (bazaya yazılmır).</summary>
    private static ExamAttempt AsExamAttempt(Exam exam, ExamClassAttempt a)
    {
        var questions = Ordered(exam);
        return new ExamAttempt
        {
            Id = a.Id,
            ExamId = exam.Id,
            StartedAt = a.StartedAt,
            ExpiresAt = a.ExpiresAt,
            SubmittedAt = a.SubmittedAt,
            Status = a.Status,
            ScorePercent = a.ScorePercent,
            CorrectCount = a.CorrectCount,
            QuestionCount = a.QuestionCount,
            PendingCount = a.PendingCount,
            Passed = IsPassed(a, exam),
            Photos = a.Photos,
            Answers = questions.Select((q, i) => new ExamAnswer
            {
                QuestionId = q.Id,
                SelectedIndex = IndexAt(a, i),
                AnswerText = TextAt(a, i, q),
                Points = PointsAt(a, i),
                IsCorrect = EarnedAt(a, i, q) == q.Points
            }).ToList()
        };
    }
}
