using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Contracts.Certificates;
using MimeduAz.Domain.Entities;

namespace MimeduAz.Application.Services;

/// <summary>
/// MİM-in imzalı, möhürlü təlim sertifikatı və admin bölməsi.
/// Möhür yalnız təlim sertifikatına vurulur; adi sınaq və resurs imtahanı köhnə görünüşdə qalır.
/// </summary>
public sealed partial class CertificateService
{
    private const int MaxTextLength = 400;
    private const int MaxSealBytes = 2 * 1024 * 1024;
    private static readonly byte[] PngHeader = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    /// <summary>
    /// Bu tarixdən əvvəlkilər sınaq üçün verilmiş sertifikatlardır — onlara real imza və möhür vurulmur.
    /// </summary>
    private static readonly DateTime SealedFrom = new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private async Task<TrainingCertificateDesign?> BuildDesignAsync(Certificate certificate, CancellationToken ct)
    {
        if (certificate.Training is not { } training || certificate.IssuedAt < SealedFrom)
        {
            return null;
        }

        var hasExam = await _db.Exams.AnyAsync(e => e.TrainingId == training.Id, ct);
        var passedExam = hasExam && await _db.ExamAttempts.AnyAsync(
            a => a.UserId == certificate.UserId && a.Passed && a.Exam!.TrainingId == training.Id, ct);

        // Adminin mətnində «imtahandan keçdiyinə görə» yazıla bilər: imtahanı verməyənə (əl ilə verilən) yazılmır.
        var body = (!hasExam || passedExam) && !string.IsNullOrWhiteSpace(training.CertificateText)
            ? training.CertificateText
            : DefaultText(training, passedExam);

        var seal = await _db.CertificateSeals.AsNoTracking().FirstOrDefaultAsync(ct);
        return new TrainingCertificateDesign(body, seal?.Stamp, seal?.Signature);
    }

    private static string DefaultText(Training training, bool exam)
    {
        var hours = training.DurationHours > 0 ? $" ({training.DurationHours} saat)" : string.Empty;
        // «“Müasir müəllim 2027” Süni intellekt…» kimi ikiqat dırnaq yazılmasın.
        var name = training.Name.IndexOfAny(new[] { '«', '“', '"' }) >= 0 ? training.Name : $"«{training.Name}»";
        return exam
            ? $"{name} təlimində{hours} iştirak etdiyinə\nvə yekun imtahandan uğurla keçdiyinə görə"
            : $"{name} təlimini{hours}\nuğurla tamamladığına görə";
    }

    public async Task<IReadOnlyList<AdminCertificateDto>> GetAllAsync(CancellationToken ct) =>
        await _db.Certificates.AsNoTracking()
            .OrderByDescending(c => c.IssuedAt)
            .Take(1000)
            .Select(c => new AdminCertificateDto(
                c.Id,
                c.Code,
                c.User!.FullName,
                c.User.Email,
                c.ExamAttemptId != null ? "Exam" : c.ResourceQuizAttemptId != null ? "Resource" : "Training",
                c.Training != null ? c.Training.Name
                    : c.ExamAttempt != null ? c.ExamAttempt.Exam!.Name
                    : c.ResourceQuizAttempt != null ? c.ResourceQuizAttempt.Quiz!.Resource!.Name
                    : c.Description,
                c.IssuedAt))
            .ToListAsync(ct);

    public async Task<CertificateSealDto> GetSealAsync(CancellationToken ct) =>
        await _db.CertificateSeals
            .Select(s => new CertificateSealDto(s.Stamp != null, s.Signature != null))
            .FirstOrDefaultAsync(ct) ?? new CertificateSealDto(false, false);

    public async Task<CertificateSealDto> SetSealAsync(string kind, Stream content, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();

        if (bytes.Length > MaxSealBytes)
        {
            throw new BadRequestException("Şəkil ən çox 2 MB ola bilər.");
        }

        if (!bytes.AsSpan().StartsWith(PngHeader))
        {
            throw new BadRequestException("Yalnız fonsuz PNG şəkil yükləyin.");
        }

        // Zədəli şəkil bütün sertifikatları sındırmasın: saxlamazdan əvvəl nümunədə yoxlanılır.
        try
        {
            _documents.Render(Sample("Nümunə"), CertificateDocumentFormat.Png,
                new TrainingCertificateDesign("Nümunə", bytes, bytes));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Yüklənən möhür/imza şəkli oxunmadı.");
            throw new BadRequestException("Şəkil oxunmadı. Başqa PNG fayl yükləyin.");
        }

        return await ChangeSealAsync(kind, bytes, ct);
    }

    public Task<CertificateSealDto> RemoveSealAsync(string kind, CancellationToken ct) => ChangeSealAsync(kind, null, ct);

    private async Task<CertificateSealDto> ChangeSealAsync(string kind, byte[]? bytes, CancellationToken ct)
    {
        var seal = await _db.CertificateSeals.FirstOrDefaultAsync(ct);
        if (seal is null)
        {
            seal = new CertificateSeal();
            _db.CertificateSeals.Add(seal);
        }

        switch (kind)
        {
            case "stamp": seal.Stamp = bytes; break;
            case "signature": seal.Signature = bytes; break;
            default: throw new BadRequestException("Yalnız möhür və ya imza yüklənə bilər.");
        }

        seal.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return new CertificateSealDto(seal.Stamp is not null, seal.Signature is not null);
    }

    public async Task<TrainingCertificateTextDto> GetTrainingTextAsync(Guid trainingId, CancellationToken ct) =>
        await ToTextDtoAsync(await RequireTrainingAsync(trainingId, ct), ct);

    public async Task<TrainingCertificateTextDto> SaveTrainingTextAsync(
        Guid trainingId, string? text, CancellationToken ct)
    {
        var training = await RequireTrainingAsync(trainingId, ct);
        training.CertificateText = CleanText(text);
        await _db.SaveChangesAsync(ct);
        return await ToTextDtoAsync(training, ct);
    }

    public async Task<CertificateDocument> PreviewAsync(Guid trainingId, string? text, CancellationToken ct)
    {
        var training = await RequireTrainingAsync(trainingId, ct);
        var hasExam = await _db.Exams.AnyAsync(e => e.TrainingId == trainingId, ct);
        var seal = await _db.CertificateSeals.AsNoTracking().FirstOrDefaultAsync(ct);

        return _documents.Render(Sample(training.Name), CertificateDocumentFormat.Png,
            new TrainingCertificateDesign(CleanText(text) ?? DefaultText(training, hasExam), seal?.Stamp, seal?.Signature));
    }

    private static Certificate Sample(string trainingName) => new()
    {
        Code = "NÜMUNƏ",
        IssuedAt = DateTime.UtcNow,
        User = new ApplicationUser { FullName = "Ad Soyad" },
        Training = new Training { Name = trainingName }
    };

    private static string? CleanText(string? text)
    {
        var clean = text?.Replace("\r", string.Empty).Trim();
        if (string.IsNullOrEmpty(clean))
        {
            return null;
        }

        return clean.Length <= MaxTextLength
            ? clean
            : throw new BadRequestException($"Mətn ən çox {MaxTextLength} simvol ola bilər.");
    }

    private async Task<Training> RequireTrainingAsync(Guid trainingId, CancellationToken ct) =>
        await _db.Trainings.FirstOrDefaultAsync(t => t.Id == trainingId, ct)
        ?? throw NotFoundException.For("Təlim", trainingId);

    private async Task<TrainingCertificateTextDto> ToTextDtoAsync(Training training, CancellationToken ct)
    {
        var hasExam = await _db.Exams.AnyAsync(e => e.TrainingId == training.Id, ct);
        return new TrainingCertificateTextDto(
            training.Id, training.CertificateText, DefaultText(training, hasExam), hasExam);
    }
}
