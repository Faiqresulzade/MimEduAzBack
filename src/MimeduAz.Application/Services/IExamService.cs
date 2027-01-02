using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Contracts.Common;
using MimeduAz.Contracts.Exams;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

/// <summary>Sınaq kataloqu filtri.</summary>
public sealed class ExamQuery
{
    public string? Subject { get; set; }
    public int? Grade { get; set; }
    public bool? IsPaid { get; set; }

    /// <summary>Yalnız Admin üçün işləyir; digərləri həmişə Approved görür.</summary>
    public ExamStatus? Status { get; set; }

    public string? Search { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

/// <summary>Sual şəkli yükləmə girişi.</summary>
public sealed record ExamImageUpload(Stream Content, string FileName, long Length);

public interface IExamService
{
    Task<PagedResult<ExamDto>> GetAsync(ExamQuery query, CancellationToken ct);
    Task<ExamDetailDto> GetByIdAsync(Guid id, CancellationToken ct);

    /// <summary>Sınağı bölmə və sualları ilə birlikdə yaradır. Moderasiyaya (Pending) düşür.</summary>
    Task<ExamDetailDto> CreateAsync(CreateExamRequest request, CancellationToken ct);

    /// <summary>İstifadəçisiz (fon işi) yaratmaq: müəllif açıq göndərilir.</summary>
    Task<ExamDetailDto> CreateAsync(CreateExamRequest request, Guid authorId, CancellationToken ct);

    /// <summary>Sınağın meta məlumatlarını yeniləyir (suallara toxunmur).</summary>
    Task<ExamDetailDto> UpdateAsync(Guid id, UpdateExamRequest request, CancellationToken ct);

    /// <summary>
    /// Bütün bölmə və sualları əvəz edir. Cəhd varsa icazə verilmir —
    /// keçmiş nəticələr etibarsız olardı. Təsdiqlənmiş sınaq yenidən moderasiyaya düşür.
    /// </summary>
    Task<ExamDetailDto> SaveSectionsAsync(Guid id, SaveExamSectionsRequest request, CancellationToken ct);

    /// <summary>Sınağı silir. Cəhd varsa 409 qaytarılır.</summary>
    /// <param name="force">Yalnız sinif nəticələri varsa, onlarla birlikdə silmək.</param>
    Task DeleteAsync(Guid id, bool force, CancellationToken ct);

    /// <summary>Sual şəkli — sınaq hələ yaradılmayıb (qaralama).</summary>
    Task<ExamImageDto> UploadImageAsync(ExamImageUpload image, CancellationToken ct);

    /// <summary>Suallar düzgün cavablarla — redaktə və moderasiya üçün.</summary>
    Task<ExamContentDto> GetContentAsync(Guid id, CancellationToken ct);

    /// <summary>Sınağı işləyənlər və sual üzrə təhlil (müəllif, admin və sınağı sinfinə verən müəllim — hərə yalnız öz siniflərini).</summary>
    Task<ExamResultsDto> GetResultsAsync(Guid id, CancellationToken ct);

    Task<IReadOnlyList<ExamClassDto>> GetClassesAsync(Guid examId, CancellationToken ct);
    Task<ExamClassDto> CreateClassAsync(Guid examId, SaveExamClassRequest request, CancellationToken ct);
    Task<ExamClassDto> UpdateClassAsync(Guid classId, SaveExamClassRequest request, CancellationToken ct);
    Task DeleteClassAsync(Guid classId, CancellationToken ct);
    Task<ExamResultDto> GetClassAttemptResultAsync(Guid attemptId, CancellationToken ct);

    /// <summary>Sinif şagirdinin yazılı cavablarına bal verir (sinfi yaradan müəllim).</summary>
    Task<ExamResultDto> GradeClassAttemptAsync(Guid attemptId, GradeExamRequest request, CancellationToken ct);

    /// <summary>Hesabla işləyənin yazılı cavablarına bal verir (müəllif və admin). Yekunda sertifikat buradan verilir.</summary>
    Task<ExamResultDto> GradeAttemptAsync(Guid attemptId, GradeExamRequest request, CancellationToken ct);

    // Yazılı cavabın şəkilləri (sinif kodu ilə — açarla, hesabla — yalnız sahibi; yoxlayan müəllim yalnız baxır).
    Task<ExamAnswerPhotoDto> AddClassPhotoAsync(Guid token, Guid questionId, ExamImageUpload image, CancellationToken ct);
    Task RemoveClassPhotoAsync(Guid token, Guid photoId, CancellationToken ct);
    Task<StoredFile> GetClassPhotoAsync(Guid token, Guid photoId, CancellationToken ct);
    Task<ExamAnswerPhotoDto> AddAttemptPhotoAsync(Guid attemptId, Guid questionId, ExamImageUpload image, CancellationToken ct);
    Task RemoveAttemptPhotoAsync(Guid attemptId, Guid photoId, CancellationToken ct);
    Task<StoredFile> GetAnswerPhotoAsync(Guid photoId, CancellationToken ct);

    /// <summary>Hesab silinəndə: istifadəçinin və siniflərindəki şagirdlərin cavab şəkillərinin faylları.</summary>
    Task<IReadOnlyList<string>> GetPhotoPathsOfUserAsync(Guid userId, CancellationToken ct);
    Task DeletePhotoFilesAsync(IReadOnlyList<string> paths, CancellationToken ct);

    /// <summary>Cəhdi silir — şagird eyni adla yenidən başlaya bilər.</summary>
    Task DeleteClassAttemptAsync(Guid attemptId, CancellationToken ct);

    // Şagird tərəfi: hesabsız, yalnız sinif kodu və cəhdin gizli açarı ilə.
    Task<ClassExamDto> GetClassExamAsync(string code, CancellationToken ct);
    Task<ClassAttemptDto> StartClassExamAsync(string code, StartClassExamRequest request, CancellationToken ct);
    Task<ClassAttemptDto> GetClassAttemptAsync(Guid token, CancellationToken ct);
    Task SaveClassAnswersAsync(Guid token, SubmitExamRequest request, CancellationToken ct);
    Task<ClassAttemptDto> SubmitClassAttemptAsync(Guid token, SubmitExamRequest request, CancellationToken ct);

    /// <summary>Düsturlu/qrafikli suallar üçün şəkil yükləyir və nisbi yolu qaytarır.</summary>
    Task<ExamImageDto> UploadQuestionImageAsync(Guid examId, ExamImageUpload image, CancellationToken ct);

    Task<IReadOnlyList<ExamDto>> GetMineAsync(CancellationToken ct);

    /// <summary>Başqa müəllimlərin sınaqları ki, cari müəllim öz sinfinə verib.</summary>
    Task<IReadOnlyList<ExamDto>> GetAssignedAsync(CancellationToken ct);

    /// <summary>Cari istifadəçinin satın aldığı sınaqlar.</summary>
    Task<IReadOnlyList<ExamDto>> GetPurchasedAsync(CancellationToken ct);

    /// <summary>
    /// Sınağı başladır: cəhd yaradır, vaxt sayğacını server tərəfdə qeyd edir
    /// və sualları düzgün cavab olmadan qaytarır. Təkrar çağırışda mövcud cəhd davam edir.
    /// </summary>
    Task<ExamRunDto> StartAsync(Guid examId, CancellationToken ct);

    /// <summary>
    /// Cavabları qiymətləndirir. Vaxt bitibsə cəhd Expired olur və sertifikat verilmir.
    /// Keçid balından yuxarı nəticədə sertifikat avtomatik verilir.
    /// </summary>
    Task<ExamResultDto> SubmitAsync(Guid attemptId, SubmitExamRequest request, CancellationToken ct);

    /// <summary>Tamamlanmış cəhdin nəticəsi — fənn üzrə bal və cavab açarı ilə.</summary>
    Task<ExamResultDto> GetResultAsync(Guid attemptId, CancellationToken ct);

    Task<IReadOnlyList<ExamAttemptSummaryDto>> GetMyAttemptsAsync(CancellationToken ct);
}
