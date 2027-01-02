using MimeduAz.Domain.Enums;

namespace MimeduAz.Contracts.Trainings;

/// <summary>Poster yükləmə modeli (ASP.NET tiplərindən asılı deyil).</summary>
public sealed record TrainingPosterUpload(Stream Content, string FileName, long Length);

public sealed record SyllabusItemDto(Guid Id, int OrderIndex, string Text);

public sealed record TrainingDto(
    Guid Id,
    string Name,
    TrainingFormat Format,
    string Description,
    decimal Price,
    int DurationHours,
    string MetaLabel,
    int? SeatLimit,
    int SeatsTaken,
    int? SeatsLeft,
    int LessonCount,
    DateTime CreatedAt,
    /// <summary>Poster şəklinin ünvanı (API-yə nisbi, məs. /uploads/trainings/...). Yoxdursa null.</summary>
    string? PosterUrl = null,
    /// <summary>Arxivdədir — yalnız admin görür.</summary>
    bool IsArchived = false,
    /// <summary>Təlimin günləri (yyyy-MM-dd). Göstərilməyibsə null.</summary>
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    /// <summary>Yekun imtahanı varsa onun id-si — sertifikat imtahandan keçənə verilir.</summary>
    Guid? ExamId = null,
    /// <summary>Posterdə köhnə tarix qalıb — admin dəyişməlidir.</summary>
    bool PosterOutdated = false,
    /// <summary>Gmail-ini yazıb Drive girişi gözləyənlərin sayı (yalnız Admin görür).</summary>
    int DrivePending = 0);

public sealed record TrainingDetailDto(
    Guid Id,
    string Name,
    TrainingFormat Format,
    string Description,
    decimal Price,
    int DurationHours,
    string MetaLabel,
    int? SeatLimit,
    int SeatsTaken,
    int? SeatsLeft,
    IReadOnlyList<SyllabusItemDto> Syllabus,
    int LessonCount,
    /// <summary>Cari istifadəçi bu təlimə yazılıbmı — frontend "Dərslərə keç" düyməsi üçün.</summary>
    bool IsEnrolled,
    DateTime CreatedAt,
    string? PosterUrl = null,
    bool IsArchived = false,
    /// <summary>Təlimin günləri (yyyy-MM-dd). Göstərilməyibsə null.</summary>
    DateOnly? StartDate = null,
    DateOnly? EndDate = null,
    /// <summary>Yekun imtahanı varsa onun id-si — sertifikat imtahandan keçənə verilir.</summary>
    Guid? ExamId = null,
    bool PosterOutdated = false);

/// <summary>
/// Təlimin bir dərsi. <see cref="VideoUrl"/> yalnız təlimə yazılmış istifadəçiyə
/// (və adminə) doldurulur — əks halda null qalır.
/// </summary>
public sealed record TrainingLessonDto(
    Guid Id,
    int OrderIndex,
    string Title,
    string Description,
    string? VideoUrl,
    int? DurationMinutes,
    bool IsCompleted,
    DateTime? CompletedAt);

/// <summary>Təlimin dərs siyahısı + istifadəçinin irəliləyişi.</summary>
public sealed record TrainingLessonsDto(
    Guid TrainingId,
    string TrainingName,
    IReadOnlyList<TrainingLessonDto> Lessons,
    int CompletedLessonCount,
    int TotalLessonCount,
    int ProgressPercent,
    EnrollmentStatus Status,
    string? CertificateCode,
    TrainingExamDto? Exam = null,
    /// <summary>Videolar Drive-dadırsa cari istifadəçinin girişi. Drive videosu yoxdursa null.</summary>
    TrainingDriveDto? Drive = null);

/// <summary>Drive videolarına giriş: Gmail yazılır, admin Drive-da paylaşıb təsdiqləyir, sonra linklər açılır.</summary>
public sealed record TrainingDriveDto(string? Email, bool Granted);

/// <summary>Təlimin yekun imtahanı — yazılmış istifadəçinin vəziyyəti ilə.</summary>
public sealed record TrainingExamDto(
    Guid ExamId,
    int QuestionCount,
    int DurationMinutes,
    int PassPercent,
    /// <summary>İmtahan hələ bağlıdırsa səbəb (təlim günü çatmayıb və ya dərslərə baxılmayıb).</summary>
    string? LockedReason,
    Guid? AttemptId,
    /// <summary>Cəhd davam edir — "Davam et".</summary>
    bool InProgress,
    bool Passed,
    int? ScorePercent,
    /// <summary>Keçməyibsə yenidən verə biləcəyi an (UTC).</summary>
    DateTime? RetryAt);

/// <summary>Dərs tamamlandıqdan sonra qayıdan yenilənmiş irəliləyiş.</summary>
public sealed record LessonProgressDto(
    Guid TrainingId,
    Guid LessonId,
    bool IsCompleted,
    int CompletedLessonCount,
    int TotalLessonCount,
    int ProgressPercent,
    EnrollmentStatus Status,
    /// <summary>Təlim bu addımla 100% tamamlanıbsa avtomatik verilən sertifikatın kodu.</summary>
    string? CertificateCode);

public sealed class CreateTrainingLessonRequest
{
    /// <summary>"replace" rejimində mövcud dərsin id-si: dərs yenilənir, baxanların işarəsi itmir.</summary>
    public Guid? Id { get; set; }

    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? VideoUrl { get; set; }
    public int? DurationMinutes { get; set; }
}

public sealed class CreateTrainingRequest
{
    public string Name { get; set; } = string.Empty;
    public TrainingFormat Format { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int DurationHours { get; set; }
    public string MetaLabel { get; set; } = string.Empty;
    public int? SeatLimit { get; set; }

    /// <summary>Təlimin günləri (yyyy-MM-dd), istəyə bağlı.</summary>
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }

    /// <summary>İctimai proqram maddələri. Boş buraxılsa dərs başlıqlarından doldurulur.</summary>
    public List<string> Syllabus { get; set; } = new();

    /// <summary>Təlimin dərsləri (video məzmunu). Sonradan da əlavə oluna bilər.</summary>
    public List<CreateTrainingLessonRequest> Lessons { get; set; } = new();
}

/// <summary>Bir daha keçirilməyən təlimi videoyazı kimi satışda saxlamaq.</summary>
public sealed class PublishRecordingRequest
{
    public string VideoUrl { get; set; } = string.Empty;

    /// <summary>Videoyazının qiyməti (0 — pulsuz). null — təlimin qiyməti qalır.</summary>
    public decimal? Price { get; set; }
}

/// <summary>Mövcud təlimə dərs əlavə etmə. <see cref="Mode"/> = "append" | "replace".</summary>
public sealed class SaveTrainingLessonsRequest
{
    public string Mode { get; set; } = "append";
    public List<CreateTrainingLessonRequest> Lessons { get; set; } = new();
}

/// <summary>"Mənim təlimlərim" siyahısı — enrollment + təlim məlumatı birlikdə.</summary>
public sealed record MyTrainingDto(
    Guid EnrollmentId,
    Guid TrainingId,
    string Name,
    TrainingFormat Format,
    string MetaLabel,
    int DurationHours,
    int ProgressPercent,
    int CompletedLessonCount,
    int TotalLessonCount,
    EnrollmentStatus Status,
    DateTime EnrolledAt,
    DateTime? CompletedAt,
    string? CertificateCode,
    Guid? ExamId = null);

/// <summary>
/// Təlimin redaktəsi. Dərslər ayrıca <c>PUT /trainings/{id}/lessons</c> ilə idarə olunur,
/// buna görə burada dərs siyahısı yoxdur.
/// </summary>
public sealed class UpdateTrainingRequest
{
    public string Name { get; set; } = string.Empty;
    public TrainingFormat Format { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int DurationHours { get; set; }
    public string MetaLabel { get; set; } = string.Empty;
    public int? SeatLimit { get; set; }

    /// <summary>Təlimin günləri (yyyy-MM-dd), istəyə bağlı.</summary>
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }

    /// <summary>
    /// Göndərilsə proqram maddələri tam əvəz olunur.
    /// null buraxılsa mövcud siyahıya toxunulmur.
    /// </summary>
    public List<string>? Syllabus { get; set; }
}

/// <summary>Təlimə yazılmış istifadəçi (admin üçün).</summary>
public sealed record TrainingEnrollmentDto(
    Guid EnrollmentId,
    Guid UserId,
    string FullName,
    string? Email,
    DateTime EnrolledAt,
    int ProgressPercent,
    bool Completed,
    string? Phone,
    string? DriveEmail = null,
    DateTime? DriveGrantedAt = null);

/// <summary>Admin ödənişi saytdan kənar alınan müəllimləri e-poçtla təlimə yazır.</summary>
public sealed class AddEnrollmentsRequest
{
    public List<string> Emails { get; set; } = new();
}

/// <param name="NotFound">Bu e-poçtla saytda hesab yoxdur — müəllim əvvəl qeydiyyatdan keçməlidir.</param>
public sealed record AddEnrollmentsResultDto(
    int Added,
    IReadOnlyList<string> AlreadyEnrolled,
    IReadOnlyList<string> NotFound,
    /// <summary>Şagird hesabları yazılmır: əvvəl hesab müəllimə çevrilməlidir.</summary>
    IReadOnlyList<string> PupilAccounts,
    IReadOnlyList<TrainingEnrollmentDto> Enrollments);

/// <summary>Təlimi səbətinə atıb, hələ ödəniş etməyən istifadəçi (Admin üçün).</summary>
public sealed record TrainingCartInterestDto(
    Guid UserId,
    string FullName,
    string? Email,
    string? Phone,
    DateTime AddedAt);
