using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Contracts.Certificates;

namespace MimeduAz.Application.Services;

public interface ICertificateService
{
    Task<IReadOnlyList<CertificateDto>> GetMineAsync(CancellationToken ct);

    /// <summary>Publik doğrulama — autentifikasiya tələb olunmur.</summary>
    Task<CertificateVerificationDto> VerifyAsync(string code, CancellationToken ct);

    /// <summary>Admin tərəfindən əl ilə təlim sertifikatı verilməsi.</summary>
    Task<CertificateDto> IssueAsync(IssueCertificateRequest request, CancellationToken ct);

    /// <summary>
    /// Uğurlu imtahan cəhdi üçün sertifikat verir. Eyni cəhd üçün təkrar çağırılarsa
    /// mövcud sertifikatı qaytarır (idempotent).
    /// </summary>
    Task<CertificateDto> IssueForQuizAttemptAsync(Guid attemptId, CancellationToken ct);

    /// <summary>
    /// Keçid balından yuxarı sınaq nəticəsi üçün sertifikat verir. Eyni cəhd üçün
    /// təkrar çağırılarsa mövcud sertifikatı qaytarır (idempotent).
    /// </summary>
    Task<CertificateDto> IssueForExamAttemptAsync(Guid attemptId, CancellationToken ct);

    /// <summary>
    /// Təlimin bütün dərsləri tamamlananda sertifikat verir. Eyni istifadəçi+təlim
    /// üçün təkrar çağırılarsa mövcud sertifikatı qaytarır (idempotent).
    /// </summary>
    Task<CertificateDto> IssueForTrainingCompletionAsync(Guid enrollmentId, CancellationToken ct);

    /// <summary>
    /// Təlimin yekun imtahanından keçənə təlim sertifikatı verir və təlimi tamamlanmış sayır (idempotent).
    /// </summary>
    Task<CertificateDto> IssueForTrainingExamAsync(Guid trainingId, Guid userId, CancellationToken ct);

    /// <summary>
    /// Sertifikatın endirilə bilən sənədini (A4 PNG və ya PDF) qaytarır.
    /// Doğrulama kimi publikdir - işəgötürən sertifikatı yükləyib yoxlaya bilsin.
    /// </summary>
    Task<CertificateDocument> RenderAsync(string code, CertificateDocumentFormat format, CancellationToken ct);

    // ---------- Admin ----------

    Task<IReadOnlyList<AdminCertificateDto>> GetAllAsync(CancellationToken ct);

    Task<CertificateSealDto> GetSealAsync(CancellationToken ct);

    /// <summary>Möhürü (<c>stamp</c>) və ya imzanı (<c>signature</c>) dəyişir. Yalnız PNG, ən çox 2 MB.</summary>
    Task<CertificateSealDto> SetSealAsync(string kind, Stream content, CancellationToken ct);

    Task<CertificateSealDto> RemoveSealAsync(string kind, CancellationToken ct);

    Task<TrainingCertificateTextDto> GetTrainingTextAsync(Guid trainingId, CancellationToken ct);

    /// <summary>Mətni saxlayır. Boş göndərilsə hazır mətnə qayıdır. Verilmiş sertifikatlar da yeni mətnlə açılır.</summary>
    Task<TrainingCertificateTextDto> SaveTrainingTextAsync(Guid trainingId, string? text, CancellationToken ct);

    /// <summary>Nümunə sertifikat (PNG): «Ad Soyad» adı ilə, bazaya heç nə yazılmır.</summary>
    Task<CertificateDocument> PreviewAsync(Guid trainingId, string? text, CancellationToken ct);
}
