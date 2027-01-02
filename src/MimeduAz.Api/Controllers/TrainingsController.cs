using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MimeduAz.Application.Services;
using MimeduAz.Contracts.Common;
using MimeduAz.Contracts.Exams;
using MimeduAz.Contracts.Folders;
using MimeduAz.Contracts.Trainings;
using MimeduAz.Domain.Constants;

namespace MimeduAz.Api.Controllers;

/// <summary>Təlimlər — kataloq, dərslər və istifadəçinin irəliləyişi.</summary>
[ApiController]
[Route("api/v1/trainings")]
[Produces("application/json")]
public sealed class TrainingsController : ControllerBase
{
    private readonly ITrainingService _trainings;
    private readonly ITrainingSyllabusAiService _syllabusAi;
    private readonly IKsqAiService _ai;

    public TrainingsController(ITrainingService trainings, ITrainingSyllabusAiService syllabusAi, IKsqAiService ai)
    {
        _ai = ai;
        _trainings = trainings;
        _syllabusAi = syllabusAi;
    }

    /// <summary>
    /// Adı, təsviri və posterə görə proqram maddələri təklif edir (saxlamır). Yalnız Admin.
    /// multipart: name, description, format?, metaLabel?, durationHours?, poster? (şəkil).
    /// </summary>
    [HttpPost("ai/syllabus")]
    [Authorize(Roles = AppRoles.Admin)]
    [RequestSizeLimit(12 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(TrainingSyllabusSuggestion), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TrainingSyllabusSuggestion>> SuggestSyllabus(
        [FromForm] string? name,
        [FromForm] string? description,
        [FromForm] string? format,
        [FromForm] string? metaLabel,
        [FromForm] int? durationHours,
        IFormFile? poster,
        CancellationToken ct)
    {
        var input = new TrainingSyllabusInput(name ?? string.Empty, description ?? string.Empty, format, metaLabel, durationHours);
        if (poster is null || poster.Length == 0)
        {
            return Ok(await _syllabusAi.SuggestAsync(input, null, ct));
        }

        await using var stream = poster.OpenReadStream();
        return Ok(await _syllabusAi.SuggestAsync(
            input, new TrainingPosterImage(stream, poster.ContentType ?? string.Empty, poster.Length), ct));
    }

    /// <summary>Bütün təlimlərin siyahısı (tutulmuş/qalan yerlər və dərs sayı ilə).</summary>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IReadOnlyList<TrainingDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TrainingDto>>> Get(CancellationToken ct) =>
        Ok(await _trainings.GetAsync(ct));

    /// <summary>
    /// Təlimin detalları və ictimai proqramı. Daxil olmuş istifadəçi üçün
    /// <c>isEnrolled</c> sahəsi də doldurulur.
    /// </summary>
    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(TrainingDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainingDetailDto>> GetById(Guid id, CancellationToken ct) =>
        Ok(await _trainings.GetByIdAsync(id, ct));

    /// <summary>Yeni təlim yaradır (dərslərlə birlikdə). Yalnız Admin.</summary>
    [HttpPost]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(TrainingDetailDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<TrainingDetailDto>> Create(CreateTrainingRequest request, CancellationToken ct)
    {
        var created = await _trainings.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>Təlimin məlumatlarını yeniləyir. Yalnız Admin.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(TrainingDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TrainingDetailDto>> Update(
        Guid id, UpdateTrainingRequest request, CancellationToken ct) =>
        Ok(await _trainings.UpdateAsync(id, request, ct));

    /// <summary>
    /// Təlimi silir. Yalnız Admin. Təlimə qeydiyyat varsa 409 qaytarılır -
    /// istifadəçilərin aldığı məzmun silinməsin deyə.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await _trainings.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>Təlimi arxivə çıxarır (ümumi siyahıda görünmür, alınmır). Yalnız Admin.</summary>
    [HttpPost("{id:guid}/archive")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(TrainingDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainingDetailDto>> Archive(Guid id, CancellationToken ct)
        => Ok(await _trainings.SetArchivedAsync(id, true, ct));

    /// <summary>Təlimi arxivdən qaytarır. Yalnız Admin.</summary>
    [HttpDelete("{id:guid}/archive")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(TrainingDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainingDetailDto>> Unarchive(Guid id, CancellationToken ct)
        => Ok(await _trainings.SetArchivedAsync(id, false, ct));

    /// <summary>Bir daha keçirilməyəcək təlimi videoyazı kimi kataloqda saxlayır. Yalnız Admin.</summary>
    [HttpPost("{id:guid}/recording")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(TrainingDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainingDetailDto>> PublishRecording(
        Guid id, PublishRecordingRequest request, CancellationToken ct)
        => Ok(await _trainings.PublishRecordingAsync(id, request, ct));

    /// <summary>
    /// Yekun imtahan üçün 15 sual təklif edir (saxlamır): təlimin proqramından və istəyə bağlı materialdan
    /// (<c>images</c> — ən çox 8 səhifə, <c>text</c> — fayldan çıxarılan mətn). Yalnız Admin.
    /// </summary>
    [HttpPost("{id:guid}/ai/exam")]
    [Authorize(Roles = AppRoles.Admin)]
    [RequestSizeLimit(60 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(ExamImportDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExamImportDto>> SuggestExam(
        Guid id, [FromForm] List<IFormFile>? images, [FromForm] string? text, CancellationToken ct)
    {
        var training = await _trainings.GetByIdAsync(id, ct);
        var streams = new List<Stream>();
        try
        {
            var uploads = (images ?? new List<IFormFile>()).Select(file =>
            {
                var stream = file.OpenReadStream();
                streams.Add(stream);
                return new KsqUpload(stream, file.ContentType ?? string.Empty, file.Length);
            }).ToList();
            return Ok(await _ai.WriteTrainingExamAsync(training, uploads, text, ct));
        }
        finally
        {
            foreach (var stream in streams) await stream.DisposeAsync();
        }
    }

    /// <summary>Təlimə yazılanların siyahısı. Yalnız Admin.</summary>
    [HttpGet("{id:guid}/enrollments")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(IReadOnlyList<TrainingEnrollmentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<TrainingEnrollmentDto>>> GetEnrollments(Guid id, CancellationToken ct)
        => Ok(await _trainings.GetEnrollmentsAsync(id, ct));

    /// <summary>Ödənişi saytdan kənar alınan müəllimləri e-poçtla təlimə yazır. Yalnız Admin.</summary>
    [HttpPost("{id:guid}/enrollments")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(AddEnrollmentsResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AddEnrollmentsResultDto>> AddEnrollments(
        Guid id, AddEnrollmentsRequest request, CancellationToken ct)
        => Ok(await _trainings.AddEnrollmentsAsync(id, request, ct));

    /// <summary>Təlimi səbətə atıb hələ ödəniş etməyənlər. Yalnız Admin.</summary>
    [HttpGet("{id:guid}/cart-interest")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(IReadOnlyList<TrainingCartInterestDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TrainingCartInterestDto>>> GetCartInterest(Guid id, CancellationToken ct)
        => Ok(await _trainings.GetCartInterestAsync(id, ct));

    /// <summary>Drive videolarına baxmaq üçün Gmail. Yalnız təlimə yazılan. Dəyişəndə giriş yenidən verilməlidir.</summary>
    [HttpPut("{id:guid}/drive-email")]
    [Authorize]
    [ProducesResponseType(typeof(TrainingLessonsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<TrainingLessonsDto>> SetDriveEmail(
        Guid id, UpdateDriveEmailRequest request, CancellationToken ct) =>
        Ok(await _trainings.SetDriveEmailAsync(id, request.Email, ct));

    /// <summary>«Giriş verildi»: admin videonu Drive-da paylaşıb, linklər müəllimə açılır. Yalnız Admin.</summary>
    [HttpPost("{id:guid}/enrollments/{enrollmentId:guid}/drive-access")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GrantDrive(Guid id, Guid enrollmentId, CancellationToken ct)
    {
        await _trainings.SetDriveAccessAsync(id, enrollmentId, true, ct);
        return NoContent();
    }

    /// <summary>Saytda Drive linklərini yenidən gizlədir. Yalnız Admin.</summary>
    [HttpDelete("{id:guid}/enrollments/{enrollmentId:guid}/drive-access")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RevokeDrive(Guid id, Guid enrollmentId, CancellationToken ct)
    {
        await _trainings.SetDriveAccessAsync(id, enrollmentId, false, ct);
        return NoContent();
    }

    /// <summary>Bir qeydiyyatı silir (məs. sınaq qeydiyyatı). Yalnız Admin.</summary>
    [HttpDelete("{id:guid}/enrollments/{enrollmentId:guid}")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveEnrollment(Guid id, Guid enrollmentId, CancellationToken ct)
    {
        await _trainings.RemoveEnrollmentAsync(id, enrollmentId, ct);
        return NoContent();
    }

    /// <summary>Cari istifadəçinin yazıldığı təlimlər (irəliləyiş və sertifikat kodu ilə).</summary>
    /// <summary>Təlimin posterini yükləyir (jpg, png, webp; maks. 5 MB). Yalnız Admin.</summary>
    [HttpPost("{id:guid}/poster")]
    [Authorize(Roles = AppRoles.Admin)]
    [RequestSizeLimit(10 * 1024 * 1024)]
    [ProducesResponseType(typeof(TrainingDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainingDetailDto>> UploadPoster(Guid id, IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new ApiErrorResponse
            {
                StatusCode = StatusCodes.Status400BadRequest,
                Message = "Şəkil göndərilməlidir.",
                Errors = new Dictionary<string, string[]> { ["file"] = new[] { "Şəkil seçilməyib." } },
                TraceId = HttpContext.TraceIdentifier
            });
        }

        await using var stream = file.OpenReadStream();
        return Ok(await _trainings.SetPosterAsync(id, new TrainingPosterUpload(stream, file.FileName, file.Length), ct));
    }

    /// <summary>«Poster düzgündür»: köhnə tarix xatırlatmasını söndürür. Yalnız Admin.</summary>
    [HttpPost("{id:guid}/poster/keep")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(TrainingDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainingDetailDto>> KeepPoster(Guid id, CancellationToken ct) =>
        Ok(await _trainings.KeepPosterAsync(id, ct));

    /// <summary>Təlimin posterini silir. Yalnız Admin.</summary>
    [HttpDelete("{id:guid}/poster")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(TrainingDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainingDetailDto>> RemovePoster(Guid id, CancellationToken ct) =>
        Ok(await _trainings.RemovePosterAsync(id, ct));

    [HttpGet("mine")]
    [Authorize]
    [ProducesResponseType(typeof(IReadOnlyList<MyTrainingDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<MyTrainingDto>>> Mine(CancellationToken ct) =>
        Ok(await _trainings.GetMineAsync(ct));

    /// <summary>
    /// Təlimin dərsləri və irəliləyiş. Video linkləri yalnız bu təlimə
    /// yazılmış istifadəçiyə (və adminə) qaytarılır — əks halda 403.
    /// </summary>
    [HttpGet("{trainingId:guid}/lessons")]
    [Authorize]
    [ProducesResponseType(typeof(TrainingLessonsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainingLessonsDto>> Lessons(Guid trainingId, CancellationToken ct) =>
        Ok(await _trainings.GetLessonsAsync(trainingId, ct));

    /// <summary>
    /// Dərsi tamamlanmış işarələyir. Bütün dərslər bitəndə təlim avtomatik
    /// tamamlanır və sertifikat verilir (kodu cavabda qayıdır).
    /// </summary>
    [HttpPost("{trainingId:guid}/lessons/{lessonId:guid}/complete")]
    [Authorize]
    [ProducesResponseType(typeof(LessonProgressDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<LessonProgressDto>> CompleteLesson(
        Guid trainingId, Guid lessonId, CancellationToken ct) =>
        Ok(await _trainings.SetLessonCompletionAsync(trainingId, lessonId, isCompleted: true, ct));

    /// <summary>Dərsin "tamamlandı" işarəsini geri götürür.</summary>
    [HttpDelete("{trainingId:guid}/lessons/{lessonId:guid}/complete")]
    [Authorize]
    [ProducesResponseType(typeof(LessonProgressDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<LessonProgressDto>> UncompleteLesson(
        Guid trainingId, Guid lessonId, CancellationToken ct) =>
        Ok(await _trainings.SetLessonCompletionAsync(trainingId, lessonId, isCompleted: false, ct));

    /// <summary>
    /// Təlimə dərs əlavə edir və ya hamısını əvəz edir. Yalnız Admin.
    /// <c>mode</c>: "append" (default) və ya "replace".
    /// </summary>
    [HttpPost("{trainingId:guid}/lessons")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(TrainingLessonsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<TrainingLessonsDto>> SaveLessons(
        Guid trainingId, SaveTrainingLessonsRequest request, CancellationToken ct) =>
        Ok(await _trainings.SaveLessonsAsync(trainingId, request, ct));
}
