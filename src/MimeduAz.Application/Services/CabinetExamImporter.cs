using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Application.Common.Options;
using MimeduAz.Contracts.Cabinets;
using MimeduAz.Contracts.Exams;
using MimeduAz.Domain.Constants;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

/// <summary>
/// Drive-dakı sınaq fayllarını (.json) kabinet dərslərinə bağlayır. Faylın adı dərsin mövzusu ilə eyni olmalıdır
/// («01. Kimyanın ilk anlayışları.json»); əvvəldəki nömrə, durğu işarəsi və böyük-kiçik hərf fərq etmir.
/// </summary>
public interface ICabinetExamImporter
{
    /// <param name="force">Admin düyməni basıb: əvvəl çıxarılmış sınaq da yenidən bağlanır.</param>
    Task<CabinetImportDto> ImportAsync(bool force, CancellationToken ct);
}

public sealed partial class CabinetExamImporter : ICabinetExamImporter
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static readonly JsonSerializerOptions Json =
        new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly IApplicationDbContext _db;
    private readonly IDriveClient _drive;
    private readonly IExamService _exams;
    private readonly IValidator<CreateExamRequest> _validator;
    private readonly GoogleDriveOptions _options;
    private readonly ILogger<CabinetExamImporter> _logger;

    public CabinetExamImporter(
        IApplicationDbContext db, IDriveClient drive, IExamService exams, IValidator<CreateExamRequest> validator,
        IOptions<GoogleDriveOptions> options, ILogger<CabinetExamImporter> logger)
    {
        _db = db;
        _drive = drive;
        _exams = exams;
        _validator = validator;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<CabinetImportDto> ImportAsync(bool force, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            return await RunAsync(force, ct);
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task<CabinetImportDto> RunAsync(bool force, CancellationToken ct)
    {
        if (!_drive.IsConfigured || string.IsNullOrWhiteSpace(_options.CabinetExamFolderId))
        {
            throw new BadRequestException("Drive bağlantısı qurulmayıb.");
        }

        if (await _drive.GetAsync(_options.CabinetExamFolderId, ct) is null)
        {
            throw new BadRequestException(
                $"Sayt sınaq qovluğunu görmür. Drive-da onu {_drive.ServiceAccountEmail} ilə «Baxan» kimi paylaşın.");
        }

        var files = (await _drive.ListChildrenAsync(_options.CabinetExamFolderId, ct))
            .Where(f => !f.IsFolder && f.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => f.ModifiedTime)
            .ToList();

        var lessons = await _db.CabinetLessons.ToListAsync(ct);
        var attached = 0;
        var problems = new List<string>();

        foreach (var lesson in lessons.Where(l => l.ExamId is null))
        {
            // Eyni adlı iki fayldan ən yenisi götürülür.
            var file = files.FirstOrDefault(f => Key(f.Name[..^5]) == Key(lesson.Title));
            if (file is null || (!force && file.Id == lesson.ExamFileId)) continue;

            try
            {
                await AttachAsync(lesson, file, ct);
                attached++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Kabinet sınağı Drive-dan bağlanmadı. Fayl: {File}", file.Name);
                problems.Add($"{file.Name}: {(ex is JsonException ? "fayl oxunmadı." : ex.Message)}");
            }
        }

        var titles = lessons.Select(l => Key(l.Title)).ToHashSet();
        return new CabinetImportDto(
            attached, files.Where(f => !titles.Contains(Key(f.Name[..^5]))).Select(f => f.Name).ToList(), problems);
    }

    private async Task AttachAsync(CabinetLesson lesson, DriveItem file, CancellationToken ct)
    {
        var root = JsonNode.Parse(await _drive.DownloadAsync(file.Id, ct)) as JsonObject ?? throw new JsonException();
        var questions = (root["sections"] as JsonArray ?? throw new JsonException())
            .SelectMany(s => s?["questions"] as JsonArray ?? throw new JsonException())
            .OfType<JsonObject>()
            .ToList();

        var request = root.Deserialize<CreateExamRequest>(Json) ?? throw new JsonException();
        // Yoxlama şəkillərdən əvvəl: yararsız fayl anbarda artıq şəkil qoymasın.
        var check = await _validator.ValidateAsync(request, ct);
        if (!check.IsValid) throw new BadRequestException(check.Errors[0].ErrorMessage);

        var targets = request.Sections.SelectMany(s => s.Questions).ToList();
        for (var i = 0; i < questions.Count; i++)
        {
            if (questions[i]["image"]?.GetValue<string>() is not { Length: > 0 } dataUrl) continue;
            var bytes = Convert.FromBase64String(dataUrl[(dataUrl.IndexOf(',') + 1)..]);
            using var stream = new MemoryStream(bytes);
            var name = dataUrl.StartsWith("data:image/jpeg", StringComparison.Ordinal) ? "sual.jpg" : "sual.png";
            targets[i].ImagePath = (await _exams.UploadImageAsync(new ExamImageUpload(stream, name, bytes.Length), ct)).ImagePath;
        }

        request.IsPrivate = true;
        request.IsPaid = false;
        request.TrainingId = null;

        var authorId = await _db.UserRoles
            .Where(ur => _db.Roles.Any(r => r.Id == ur.RoleId && r.Name == AppRoles.Admin))
            .Join(_db.Users, ur => ur.UserId, u => u.Id, (_, u) => u)
            .OrderBy(u => u.CreatedAt)
            .Select(u => u.Id)
            .FirstAsync(ct);

        var created = await _exams.CreateAsync(request, authorId, ct);
        var exam = await _db.Exams.FirstAsync(e => e.Id == created.Id, ct);
        exam.Status = ExamStatus.Approved;
        exam.ApprovedAt = DateTime.UtcNow;
        lesson.ExamId = exam.Id;
        lesson.ExamFileId = file.Id;
        await _db.SaveChangesAsync(ct);
    }

    private static string Key(string title)
    {
        var text = LeadingNumber().Replace(title.Normalize(), "").Replace('İ', 'i').Replace('I', 'ı').ToLowerInvariant();
        return string.Concat(text.Where(char.IsLetterOrDigit));
    }

    [GeneratedRegex(@"^\s*\d+\s*[.)]\s*")]
    private static partial Regex LeadingNumber();
}
