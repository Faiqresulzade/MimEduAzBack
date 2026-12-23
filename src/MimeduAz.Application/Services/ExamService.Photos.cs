using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Contracts.Exams;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

/// <summary>
/// Yazılı cavabın şəkilləri. Uşağın dəftəri açıq ünvanla verilmir: fayl "private/" altındadır və yalnız
/// cavabı yazana (hesab və ya cəhdin açarı) və onu yoxlayan müəllimə oxunub göndərilir.
/// </summary>
public sealed partial class ExamService
{
    public const int MaxPhotosPerQuestion = 3;
    private const string PhotoFolder = "private/exam-answers";

    // ------------------------------------------------------------ Sinif kodu ilə (hesabsız)

    public async Task<ExamAnswerPhotoDto> AddClassPhotoAsync(
        Guid token, Guid questionId, ExamImageUpload image, CancellationToken ct)
    {
        var (attempt, exam) = await LoadByTokenAsync(token, ct);
        RequireRunning(attempt.Status, attempt.ExpiresAt);
        return await AddPhotoAsync(
            exam, attempt.Photos, new ExamAnswerPhoto { ClassAttemptId = attempt.Id, QuestionId = questionId }, image, ct);
    }

    public async Task RemoveClassPhotoAsync(Guid token, Guid photoId, CancellationToken ct)
    {
        var (attempt, _) = await LoadByTokenAsync(token, ct);
        RequireRunning(attempt.Status, attempt.ExpiresAt);
        await RemovePhotoAsync(attempt.Photos, photoId, ct);
    }

    public async Task<StoredFile> GetClassPhotoAsync(Guid token, Guid photoId, CancellationToken ct)
    {
        var photo = await _db.ExamAnswerPhotos.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == photoId && p.ClassAttempt!.Token == token, ct);
        return await OpenPhotoAsync(photo, ct);
    }

    // ------------------------------------------------------------ Hesabla

    public async Task<ExamAnswerPhotoDto> AddAttemptPhotoAsync(
        Guid attemptId, Guid questionId, ExamImageUpload image, CancellationToken ct)
    {
        var attempt = await LoadMyRunningAttemptAsync(attemptId, ct);
        var exam = await LoadWithContentAsync(attempt.ExamId, tracking: false, ct);
        return await AddPhotoAsync(
            exam, attempt.Photos, new ExamAnswerPhoto { AttemptId = attempt.Id, QuestionId = questionId }, image, ct);
    }

    public async Task RemoveAttemptPhotoAsync(Guid attemptId, Guid photoId, CancellationToken ct) =>
        await RemovePhotoAsync((await LoadMyRunningAttemptAsync(attemptId, ct)).Photos, photoId, ct);

    /// <summary>Cavabı yazan, sinfin müəllimi; hesabla işləyənin cavabını sınağın müəllifi və admin də görür.</summary>
    public async Task<StoredFile> GetAnswerPhotoAsync(Guid photoId, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var photo = await _db.ExamAnswerPhotos.AsNoTracking()
            .Include(p => p.Attempt).ThenInclude(a => a!.Exam)
            .Include(p => p.ClassAttempt).ThenInclude(a => a!.Class).ThenInclude(c => c!.Exam)
            .FirstOrDefaultAsync(p => p.Id == photoId, ct);

        if (photo?.ClassAttempt?.Class is { } entity)
        {
            RequireClassOwner(entity);
        }
        else if (photo?.Attempt is { } attempt && attempt.UserId != userId && !IsAuthorOrAdmin(attempt.Exam!))
        {
            throw new ForbiddenException("Bu cavab sizə aid deyil.");
        }

        return await OpenPhotoAsync(photo, ct);
    }

    // ------------------------------------------------------------ Hesab silinəndə

    public async Task<IReadOnlyList<string>> GetPhotoPathsOfUserAsync(Guid userId, CancellationToken ct) =>
        await PhotoPathsAsync(p => p.Attempt!.UserId == userId || p.ClassAttempt!.Class!.OwnerId == userId, ct);

    public async Task DeletePhotoFilesAsync(IReadOnlyList<string> paths, CancellationToken ct)
    {
        foreach (var path in paths)
        {
            try
            {
                await _files.DeleteAsync(path, ct);
            }
            catch (Exception ex)
            {
                // Faylın qalması silmə əməliyyatını pozmamalıdır.
                _logger.LogWarning(ex, "Cavab şəkli silinə bilmədi: {Path}", path);
            }
        }
    }

    // ------------------------------------------------------------ Köməkçilər

    private static IReadOnlyList<Guid>? PhotoIds(ExamAttempt attempt, ExamQuestion question) =>
        question.Kind != ExamQuestionKind.Written
            ? null
            : attempt.Photos.Where(p => p.QuestionId == question.Id).OrderBy(p => p.CreatedAt).Select(p => p.Id).ToList();

    private Task<List<string>> PhotoPathsAsync(Expression<Func<ExamAnswerPhoto, bool>> filter, CancellationToken ct) =>
        _db.ExamAnswerPhotos.Where(filter).Select(p => p.Path).ToListAsync(ct);

    private static void RequireRunning(ExamAttemptStatus status, DateTime expiresAt)
    {
        if (status != ExamAttemptStatus.InProgress || DateTime.UtcNow > expiresAt + SubmitGrace)
        {
            throw new ConflictException("Sınaq bitib, şəkilləri dəyişmək olmaz.");
        }
    }

    private async Task<ExamAttempt> LoadMyRunningAttemptAsync(Guid attemptId, CancellationToken ct)
    {
        var userId = _currentUser.RequireUserId();
        var attempt = await _db.ExamAttempts.Include(a => a.Photos)
                          .FirstOrDefaultAsync(a => a.Id == attemptId && a.UserId == userId, ct)
                      ?? throw NotFoundException.For("Sınaq cəhdi", attemptId);
        RequireRunning(attempt.Status, attempt.ExpiresAt);
        return attempt;
    }

    private async Task<ExamAnswerPhotoDto> AddPhotoAsync(
        Exam exam, IEnumerable<ExamAnswerPhoto> existing, ExamAnswerPhoto photo, ExamImageUpload image, CancellationToken ct)
    {
        if (!Ordered(exam).Any(q => q.Id == photo.QuestionId && q.Kind == ExamQuestionKind.Written))
        {
            throw new BadRequestException("Şəkil yalnız yazılı cavaba əlavə olunur.");
        }

        if (existing.Count(p => p.QuestionId == photo.QuestionId) >= MaxPhotosPerQuestion)
        {
            throw new ConflictException($"Bir suala ən çox {MaxPhotosPerQuestion} şəkil əlavə etmək olar.");
        }

        ValidateImage(image);
        // Fayl hesabsız gəlir: ad və uzantıya yox, məzmununa inanılır.
        photo.Path = await _files.SaveAsync(image.Content, "cavab" + await ImageExtensionAsync(image.Content, ct), ct, PhotoFolder);
        _db.ExamAnswerPhotos.Add(photo);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch
        {
            await DeletePhotoFilesAsync(new[] { photo.Path }, CancellationToken.None);
            throw;
        }

        return new ExamAnswerPhotoDto(photo.Id);
    }

    private async Task RemovePhotoAsync(IEnumerable<ExamAnswerPhoto> photos, Guid photoId, CancellationToken ct)
    {
        // Təkrar silmə (internet kəsilib) xəta deyil.
        if (photos.FirstOrDefault(p => p.Id == photoId) is not { } photo) return;
        _db.ExamAnswerPhotos.Remove(photo);
        await _db.SaveChangesAsync(ct);
        await DeletePhotoFilesAsync(new[] { photo.Path }, ct);
    }

    private async Task<StoredFile> OpenPhotoAsync(ExamAnswerPhoto? photo, CancellationToken ct)
    {
        if (photo is null) throw new NotFoundException("Şəkil tapılmadı.");
        try
        {
            return new StoredFile(await _files.GetAsync(photo.Path, ct), "cavab" + Path.GetExtension(photo.Path));
        }
        catch (FileNotFoundException)
        {
            throw new NotFoundException("Şəkil tapılmadı.");
        }
    }

    private static async Task<string> ImageExtensionAsync(Stream content, CancellationToken ct)
    {
        var head = new byte[12];
        var read = await content.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, ct);
        content.Position = 0;

        if (read == head.Length)
        {
            if (head.AsSpan(0, 3).SequenceEqual(new byte[] { 0xFF, 0xD8, 0xFF })) return ".jpg";
            if (head.AsSpan(0, 4).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47 })) return ".png";
            if (head.AsSpan(0, 4).SequenceEqual("RIFF"u8) && head.AsSpan(8, 4).SequenceEqual("WEBP"u8)) return ".webp";
        }

        throw new ValidationFailedException("file", "Yalnız şəkil göndərin (JPG və ya PNG).");
    }
}
