using MimeduAz.Domain.Enums;

namespace MimeduAz.Contracts.Exams;

/// <summary>Sınaq kataloqundakı sətir. Suallar burada YOXDUR.</summary>
public sealed record ExamDto(
    Guid Id,
    string Name,
    string Subject,
    int? Grade,
    Guid AuthorId,
    string AuthorName,
    int DurationMinutes,
    int PassPercent,
    bool IsPaid,
    decimal Price,
    ExamStatus Status,
    int SectionCount,
    int QuestionCount,
    /// <summary>Neçə nəfər bu sınağı verib (tamamlanmış cəhd sayı).</summary>
    int AttemptCount,
    bool IsPurchased,
    /// <summary>Cari istifadəçi sınağa indi başlaya bilirmi (pulsuzdur / alıb / müəllifidir / admindir).</summary>
    bool CanAccess,
    DateTime CreatedAt,
    DateTime? ApprovedAt,
    /// <summary>Yalnız müəllimin sinfi üçün — kataloqda yoxdur.</summary>
    bool IsPrivate = false,
    string? RejectionReason = null,
    /// <summary>Təlimin yekun imtahanıdırsa təlimin id-si.</summary>
    Guid? TrainingId = null,
    /// <summary>DİM sınağıdırsa ümumi ən yüksək bal, adi sınaqda null.</summary>
    int? DimMax = null,
    bool IsGraduation = false);

/// <summary>Sınağın detalı — bölmələr və hər bölmədəki sual sayı. Sualların özü YOXDUR.</summary>
public sealed record ExamDetailDto(
    Guid Id,
    string Name,
    string Description,
    string Subject,
    int? Grade,
    Guid AuthorId,
    string AuthorName,
    int DurationMinutes,
    int PassPercent,
    bool IsPaid,
    decimal Price,
    ExamStatus Status,
    string? RejectionReason,
    IReadOnlyList<ExamSectionSummaryDto> Sections,
    int QuestionCount,
    int AttemptCount,
    bool IsPurchased,
    bool CanAccess,
    /// <summary>Cari istifadəçinin bu sınaq üzrə cəhdi (varsa) — "davam et" və ya "nəticəyə bax" üçün.</summary>
    ExamAttemptSummaryDto? MyAttempt,
    DateTime CreatedAt,
    DateTime? ApprovedAt,
    /// <summary>Müəllifin ixtisası admin tərəfindən təsdiqlənib.</summary>
    bool AuthorVerified,
    bool IsPrivate = false,
    Guid? TrainingId = null);

public sealed record ExamSectionSummaryDto(
    Guid Id,
    int OrderIndex,
    string Subject,
    int QuestionCount,
    int? DimMax = null,
    /// <summary>true — buraxılış (səhv düzü aparmır), false — qəbul bloku.</summary>
    bool IsGraduation = false);

// ---------------------------------------------------------------- Sınaq gedişi

/// <summary>Sınaq başladıldıqda qaytarılan paket: suallar + server tərəfli vaxt.</summary>
public sealed record ExamRunDto(
    Guid AttemptId,
    Guid ExamId,
    string ExamName,
    int DurationMinutes,
    DateTime StartedAt,
    /// <summary>Cavabların qəbul olunduğu son an. Sayğac buna görə qurulmalıdır.</summary>
    DateTime ExpiresAt,
    /// <summary>Qalan saniyə — brauzerin saatı yanlışdırsa da düzgün başlanğıc nöqtəsi.</summary>
    int RemainingSeconds,
    IReadOnlyList<ExamRunSectionDto> Sections,
    int QuestionCount,
    /// <summary>DİM qəbul sınağıdırsa ümumi ən yüksək bal (4 səhv qapalı cavab 1 düzü aparır).</summary>
    int? DimMax = null,
    /// <summary>true — buraxılış (səhv düzü aparmır), false — qəbul bloku.</summary>
    bool IsGraduation = false);

public sealed record ExamRunSectionDto(
    Guid Id,
    int OrderIndex,
    string Subject,
    IReadOnlyList<ExamRunQuestionDto> Questions);

/// <summary>Sınaq gedərkən göstərilən sual. Düzgün cavab BURADA YOXDUR.</summary>
public sealed record ExamRunQuestionDto(
    Guid Id,
    int OrderIndex,
    string QuestionText,
    /// <summary>Sual şəklinin publik URL-i (varsa). Düsturlu/qrafikli suallar üçün.</summary>
    string? ImageUrl,
    /// <summary>Açıq sualda boşdur.</summary>
    IReadOnlyList<string> Options,
    ExamQuestionKind Kind = ExamQuestionKind.Closed,
    /// <summary>Açıq sualda cavabın yazılış nümunəsi (düzgün cavab deyil).</summary>
    string? AnswerHint = null,
    bool OrderMatters = false,
    /// <summary>Uyğunluqda sol bəndlər — hərəsi üçün bir xana. Cavab «1-a,c; 2-b» kimi göndərilir.</summary>
    IReadOnlyList<string>? MatchKeys = null,
    int MaxPoints = 1,
    /// <summary>Yazılı cavaba artıq yüklənmiş şəkillər.</summary>
    IReadOnlyList<Guid>? Photos = null,
    /// <summary>Ortaq mətn (oxu mətni); ardıcıl suallarda eynidirsə bir dəfə göstərilir.</summary>
    string? Passage = null);

public sealed class SubmitExamRequest
{
    public List<SubmitExamAnswerRequest> Answers { get; set; } = new();
}

public sealed class SubmitExamAnswerRequest
{
    public Guid QuestionId { get; set; }

    /// <summary>Seçilmiş variantın indeksi. Sual cavabsız buraxılıbsa null göndərin.</summary>
    public int? SelectedIndex { get; set; }

    /// <summary>Açıq sualın cavabı.</summary>
    public string? AnswerText { get; set; }
}

// ---------------------------------------------------------------- Nəticə

/// <summary>Cəhdin qısa xülasəsi (siyahılar üçün).</summary>
public sealed record ExamAttemptSummaryDto(
    Guid Id,
    Guid ExamId,
    string ExamName,
    ExamAttemptStatus Status,
    int ScorePercent,
    int CorrectCount,
    int QuestionCount,
    bool Passed,
    DateTime StartedAt,
    DateTime ExpiresAt,
    DateTime? SubmittedAt,
    string? CertificateCode,
    /// <summary>Müəllimin hələ yoxlamadığı yazılı cavablar.</summary>
    int PendingCount = 0);

/// <summary>Sınaq bitdikdən sonrakı tam nəticə: fənn üzrə bal + cavab açarı.</summary>
public sealed record ExamResultDto(
    Guid AttemptId,
    Guid ExamId,
    string ExamName,
    ExamAttemptStatus Status,
    int ScorePercent,
    int CorrectCount,
    int QuestionCount,
    int PassPercent,
    bool Passed,
    DateTime StartedAt,
    DateTime? SubmittedAt,
    /// <summary>Sınağa sərf olunan vaxt (saniyə).</summary>
    int ElapsedSeconds,
    IReadOnlyList<ExamSectionResultDto> Sections,
    string? CertificateCode,
    /// <summary>Təlim imtahanıdırsa təlimin id-si. Keçməyənə cavab açarı (suallar) boş gəlir.</summary>
    Guid? TrainingId = null,
    /// <summary>Təlim imtahanını yenidən verə biləcəyi an (UTC).</summary>
    DateTime? RetryAt = null,
    /// <summary>0-dan böyükdürsə bal yekun deyil: bu qədər yazılı cavabı müəllim hələ yoxlamayıb.</summary>
    int PendingCount = 0,
    decimal Points = 0,
    int MaxPoints = 0,
    /// <summary>DİM sınağında ən yüksək bal; onda <c>points</c> DİM balıdır.</summary>
    int? DimMax = null,
    /// <summary>Səhv seçilən qapalı suallar (boş buraxılanlar yox).</summary>
    int WrongCount = 0,
    /// <summary>true — buraxılış (səhv düzü aparmır), false — qəbul bloku.</summary>
    bool IsGraduation = false,
    /// <summary>Kabinet sınağıdırsa kabinetin id-si — nəticədən ora qayıtmaq üçün.</summary>
    Guid? CabinetId = null);

/// <summary>Bir fənn bölməsi üzrə nəticə.</summary>
public sealed record ExamSectionResultDto(
    Guid SectionId,
    string Subject,
    int CorrectCount,
    int QuestionCount,
    int ScorePercent,
    IReadOnlyList<ExamAnswerReviewDto> Questions,
    decimal Points = 0,
    int MaxPoints = 0,
    int WrongCount = 0,
    int? DimMax = null,
    /// <summary>true — buraxılış (səhv düzü aparmır), false — qəbul bloku.</summary>
    bool IsGraduation = false);

/// <summary>Nəticə ekranındakı sual təhlili — burada düzgün cavab AÇIQ göndərilir.</summary>
public sealed record ExamAnswerReviewDto(
    Guid QuestionId,
    int OrderIndex,
    string QuestionText,
    string? ImageUrl,
    IReadOnlyList<string> Options,
    int CorrectOptionIndex,
    int? SelectedIndex,
    bool IsCorrect,
    ExamQuestionKind Kind = ExamQuestionKind.Closed,
    string? AnswerText = null,
    string? CorrectAnswer = null,
    /// <summary>Qazanılan bal; null — müəllim hələ yoxlamayıb.</summary>
    decimal? Points = null,
    int MaxPoints = 1,
    /// <summary>Yazılı cavabın şəkilləri: <c>GET /exams/answer-photos/{id}</c>, sinif şagirdi üçün <c>GET /class-exams/attempts/{token}/photos/{id}</c>.</summary>
    IReadOnlyList<Guid>? Photos = null,
    /// <summary>Ortaq mətn (oxu mətni); ardıcıl suallarda eynidirsə bir dəfə göstərilir.</summary>
    string? Passage = null);

public sealed record ExamAnswerPhotoDto(Guid Id);

// ---------------------------------------------------------------- Yaratma / redaktə

public sealed class CreateExamRequest
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public int? Grade { get; set; }
    public int DurationMinutes { get; set; }
    public int PassPercent { get; set; } = 60;
    public bool IsPaid { get; set; }
    public decimal Price { get; set; }

    /// <summary>Yalnız öz sinfi üçün: moderasiyaya və kataloqa düşmür. Ödənişli ola bilməz.</summary>
    public bool IsPrivate { get; set; }

    /// <summary>Təlimin yekun imtahanı (yalnız Admin). Moderasiyasız hazır olur, kataloqa düşmür.</summary>
    public Guid? TrainingId { get; set; }

    public List<CreateExamSectionRequest> Sections { get; set; } = new();
}

/// <summary>Sınağın meta məlumatları. Suallar ayrıca endpoint ilə idarə olunur.</summary>
public sealed class UpdateExamRequest
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public int? Grade { get; set; }
    public int DurationMinutes { get; set; }
    public int PassPercent { get; set; } = 60;
    public bool IsPaid { get; set; }
    public decimal Price { get; set; }

    /// <summary>null — dəyişmir (köhnə tətbiqlər göndərmir).</summary>
    public bool? IsPrivate { get; set; }
}

public sealed class CreateExamSectionRequest
{
    public string Subject { get; set; } = string.Empty;

    /// <summary>DİM qəbul sınağı: fənnin ən yüksək balı, 100 və ya 150. Bütün bölmələrdə olmalıdır. null — adi sınaq.</summary>
    public int? DimMax { get; set; }

    /// <summary>DİM buraxılış fənni (səhv düzü aparmır); onda <see cref="DimMax"/> 100-dür.</summary>
    public bool IsGraduation { get; set; }
    public List<CreateExamQuestionRequest> Questions { get; set; } = new();
}

public sealed class CreateExamQuestionRequest
{
    /// <summary>Sual mətni. Sual tamamilə şəkildən ibarətdirsə boş buraxıla bilər.</summary>
    public string QuestionText { get; set; } = string.Empty;

    /// <summary>Bir neçə suala aid ortaq mətn — hər sualda eyni yazılır.</summary>
    public string? Passage { get; set; }

    /// <summary>
    /// <c>POST /exams/{id}/images</c> cavabındakı <c>imagePath</c> dəyəri.
    /// Düsturlu/qrafikli suallar üçün.
    /// </summary>
    public string? ImagePath { get; set; }

    public List<string> Options { get; set; } = new();
    public int CorrectOptionIndex { get; set; }

    /// <summary>Göndərilməsə qapalı sualdır. Açıq tipdə <c>options</c> boş, <c>correctAnswer</c> dolu olur.</summary>
    public ExamQuestionKind Kind { get; set; } = ExamQuestionKind.Closed;
    public string? CorrectAnswer { get; set; }
    public string? AnswerHint { get; set; }
    public bool OrderMatters { get; set; }

    /// <summary>Sualın balı (1–100). Göndərilməsə 1.</summary>
    public int Points { get; set; } = 1;
}

/// <summary>Müəllimin yazılı cavablara verdiyi ballar. Göndərilməyən suallar dəyişmir.</summary>
public sealed class GradeExamRequest
{
    public List<GradeExamAnswerRequest> Grades { get; set; } = new();
}

public sealed class GradeExamAnswerRequest
{
    public Guid QuestionId { get; set; }

    /// <summary>0-dan sualın balına qədər; null — balı silir (yenidən yoxlanacaq).</summary>
    public decimal? Points { get; set; }
}

/// <summary>Sınağın bütün bölmə və suallarını əvəz edir.</summary>
public sealed class SaveExamSectionsRequest
{
    public List<CreateExamSectionRequest> Sections { get; set; } = new();
}

/// <summary>Sual şəkli yükləndikdən sonra qaytarılan yol.</summary>
public sealed record ExamImageDto(string ImagePath, string ImageUrl);

public sealed class RejectExamRequest
{
    public string? Reason { get; set; }
}

// ---------------------------------------------------------------- Müəllim: redaktə və nəticələr

/// <summary>Redaktə və moderasiya üçün tam məzmun (düzgün cavablarla). Yalnız müəllif və admin.</summary>
public sealed record ExamContentDto(
    Guid Id,
    string Name,
    string Description,
    string Subject,
    int? Grade,
    int DurationMinutes,
    int PassPercent,
    bool IsPaid,
    decimal Price,
    bool IsPrivate,
    ExamStatus Status,
    string? RejectionReason,
    /// <summary>Cəhd varsa suallar dəyişdirilmir — nüsxəsini çıxarmaq olar.</summary>
    int AttemptCount,
    IReadOnlyList<ExamContentSectionDto> Sections,
    Guid? TrainingId = null);

public sealed record ExamContentSectionDto(
    string Subject, IReadOnlyList<ExamContentQuestionDto> Questions, int? DimMax = null,
    bool IsGraduation = false);

public sealed record ExamContentQuestionDto(
    string QuestionText,
    string? ImagePath,
    string? ImageUrl,
    IReadOnlyList<string> Options,
    int CorrectOptionIndex,
    ExamQuestionKind Kind = ExamQuestionKind.Closed,
    string? CorrectAnswer = null,
    string? AnswerHint = null,
    bool OrderMatters = false,
    int Points = 1,
    string? Passage = null);

/// <summary>Sınağı işləyənlərin hamısı: hesabla işləyənlər və sinif kodu ilə işləyənlər.</summary>
public sealed record ExamResultsDto(
    Guid ExamId,
    string ExamName,
    int PassPercent,
    int QuestionCount,
    IReadOnlyList<ExamResultRowDto> Rows,
    IReadOnlyList<ExamQuestionStatDto> Questions,
    IReadOnlyList<ExamClassDto> Classes,
    int? DimMax = null,
    /// <summary>true — buraxılış (səhv düzü aparmır), false — qəbul bloku.</summary>
    bool IsGraduation = false);

public sealed record ExamResultRowDto(
    Guid Id,
    string Name,
    /// <summary>null — saytdakı hesabı ilə işləyib.</summary>
    Guid? ClassId,
    string? ClassName,
    ExamAttemptStatus Status,
    int ScorePercent,
    int CorrectCount,
    int QuestionCount,
    bool Passed,
    DateTime StartedAt,
    DateTime? SubmittedAt,
    int ElapsedSeconds,
    /// <summary>Sualların sırası ilə seçilmiş variant; -1 — cavabsız. Açıq sualda 0 — düz, 1 — səhv.</summary>
    IReadOnlyList<int> Answers,
    /// <summary>Açıq suallarda yazılan cavab, sualların sırası ilə; sınaqda açıq sual yoxdursa null.</summary>
    IReadOnlyList<string>? Texts = null,
    int PendingCount = 0,
    /// <summary>Yazılı və ya balı 1-dən çox sual varsa hər sualdan qazanılan bal (null — yoxlanmayıb), yoxdursa null.</summary>
    IReadOnlyList<decimal?>? Points = null,
    /// <summary>DİM sınağında balı, adi sınaqda null.</summary>
    decimal? DimScore = null,
    int WrongCount = 0);

public sealed record ExamQuestionStatDto(
    string Subject,
    string QuestionText,
    string? ImageUrl,
    /// <summary>Açıq sualda həmişə 0 (bax <see cref="ExamResultRowDto.Answers"/>).</summary>
    int CorrectOptionIndex,
    ExamQuestionKind Kind = ExamQuestionKind.Closed,
    string? CorrectAnswer = null,
    int MaxPoints = 1);

public sealed record ExamClassDto(
    Guid Id,
    Guid ExamId,
    string Name,
    string Code,
    bool IsOpen,
    bool ShowAnswers,
    int AttemptCount,
    DateTime CreatedAt);

public sealed class SaveExamClassRequest
{
    public string Name { get; set; } = string.Empty;
    public bool IsOpen { get; set; } = true;
    public bool ShowAnswers { get; set; }
}

// ---------------------------------------------------------------- Şagird: sinif kodu ilə, hesabsız

public sealed record ClassExamDto(
    string Code,
    string ExamName,
    string Subject,
    string ClassName,
    string TeacherName,
    int QuestionCount,
    int DurationMinutes,
    bool IsOpen,
    int? DimMax = null,
    /// <summary>true — buraxılış (səhv düzü aparmır), false — qəbul bloku.</summary>
    bool IsGraduation = false);

public sealed class StartClassExamRequest
{
    public string Name { get; set; } = string.Empty;
}

/// <summary>Cəhdin vəziyyəti: gedirsə <see cref="Run"/>, bitibsə <see cref="Finish"/> doludur.</summary>
public sealed record ClassAttemptDto(
    Guid Token,
    string StudentName,
    string ClassName,
    ExamRunDto? Run,
    /// <summary>Serverdə saxlanmış cavablar (sual id → variant) — səhifə yenilənəndə bərpa üçün.</summary>
    IReadOnlyDictionary<Guid, int> SavedAnswers,
    ClassFinishDto? Finish,
    /// <summary>Açıq sualların saxlanmış cavabları.</summary>
    IReadOnlyDictionary<Guid, string>? SavedTexts = null);

public sealed record ClassFinishDto(
    int ScorePercent,
    int CorrectCount,
    int QuestionCount,
    /// <summary>Müəllim icazə veribsə düzgün cavablarla təhlil, yoxsa null.</summary>
    ExamResultDto? Review,
    int PendingCount = 0,
    decimal? DimScore = null,
    int? DimMax = null,
    int WrongCount = 0,
    /// <summary>true — buraxılış (səhv düzü aparmır), false — qəbul bloku.</summary>
    bool IsGraduation = false);
