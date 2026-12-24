using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MimeduAz.Application.Services;
using MimeduAz.Contracts.Common;
using MimeduAz.Contracts.Exams;
using MimeduAz.Domain.Constants;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Api.Controllers;

/// <summary>Sınaqlar — müəllimlər yaradır və satır, iştirakçılar vaxt limiti ilə verir.</summary>
[ApiController]
[Route("api/v1/exams")]
[Produces("application/json")]
public sealed class ExamsController : ControllerBase
{
    private readonly IExamService _exams;

    private readonly IKsqAiService _ai;

    public ExamsController(IExamService exams, IKsqAiService ai)
    {
        _exams = exams;
        _ai = ai;
    }

    /// <summary>Sınaq kataloqu. Publik — default olaraq yalnız təsdiqlənmiş sınaqlar.</summary>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(PagedResult<ExamDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<ExamDto>>> Get(
        [FromQuery] string? subject,
        [FromQuery] int? grade,
        [FromQuery] bool? isPaid,
        [FromQuery] ExamStatus? status,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var query = new ExamQuery
        {
            Subject = subject,
            Grade = grade,
            IsPaid = isPaid,
            Status = status,
            Search = search,
            Page = page,
            PageSize = pageSize
        };

        return Ok(await _exams.GetAsync(query, ct));
    }

    /// <summary>
    /// Sınağın detalı: bölmələr və hər bölmədəki sual sayı.
    /// Sualların özü burada YOXDUR — onlar yalnız <c>POST /exams/{id}/start</c> ilə açılır.
    /// </summary>
    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(ExamDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExamDetailDto>> GetById(Guid id, CancellationToken ct) =>
        Ok(await _exams.GetByIdAsync(id, ct));

    /// <summary>Yeni sınaq yaradır (bölmələr və suallarla). Moderasiyaya düşür.</summary>
    [HttpPost]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [ProducesResponseType(typeof(ExamDetailDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ExamDetailDto>> Create(CreateExamRequest request, CancellationToken ct)
    {
        var created = await _exams.CreateAsync(request, ct);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>Sınağın meta məlumatlarını yeniləyir. Suallara toxunmur.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [ProducesResponseType(typeof(ExamDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExamDetailDto>> Update(
        Guid id, UpdateExamRequest request, CancellationToken ct) =>
        Ok(await _exams.UpdateAsync(id, request, ct));

    /// <summary>
    /// Sınağın bütün bölmə və suallarını əvəz edir. Kimsə sınağı veribsə 409 qaytarılır.
    /// Təsdiqlənmiş sınaq məzmunu dəyişəndə yenidən moderasiyaya düşür.
    /// </summary>
    [HttpPut("{id:guid}/sections")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [ProducesResponseType(typeof(ExamDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExamDetailDto>> SaveSections(
        Guid id, SaveExamSectionsRequest request, CancellationToken ct) =>
        Ok(await _exams.SaveSectionsAsync(id, request, ct));

    /// <summary>Sınağı silir. Kimsə sınağı veribsə 409 qaytarılır.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, [FromQuery] bool force = false, CancellationToken ct = default)
    {
        await _exams.DeleteAsync(id, force, ct);
        return NoContent();
    }

    /// <summary>
    /// Sual şəkli yükləyir (düstur, qrafik, cədvəl üçün). Cavabdakı <c>imagePath</c>
    /// dəyəri sual yaradılarkən <c>imagePath</c> sahəsinə yazılmalıdır.
    /// </summary>
    [HttpPost("{id:guid}/images")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [RequestSizeLimit(10 * 1024 * 1024)]
    [ProducesResponseType(typeof(ExamImageDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ExamImageDto>> UploadImage(
        Guid id, IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length == 0) return NoImage();

        await using var stream = file.OpenReadStream();
        var upload = new ExamImageUpload(stream, file.FileName, file.Length);

        return Ok(await _exams.UploadQuestionImageAsync(id, upload, ct));
    }

    /// <summary>Müəllim adi sınaqlarını sata bilirmi.</summary>
    [HttpGet("sale-permission")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    public async Task<ActionResult<ExamSalePermissionDto>> SalePermission(
        [FromServices] IExamRightsService rights, CancellationToken ct) => Ok(await rights.GetMyPermissionAsync(ct));

    /// <summary>Satış icazəsi istəyir — adminlərə bildiriş gedir (həftədə bir dəfə).</summary>
    [HttpPost("sale-permission")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    public async Task<ActionResult<ExamSalePermissionDto>> RequestSalePermission(
        [FromServices] IExamRightsService rights, CancellationToken ct) => Ok(await rights.RequestPermissionAsync(ct));

    /// <summary>Kataloqdakı sınaqdan şikayət (məs. sualları başqasınındır).</summary>
    [HttpPost("{id:guid}/report")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Report(
        Guid id, ReportExamRequest request, [FromServices] IExamRightsService rights, CancellationToken ct)
    {
        await rights.ReportAsync(id, request, ct);
        return NoContent();
    }

    /// <summary>Sual şəkli — sınaq hələ yaradılmayıb (qaralama).</summary>
    [HttpPost("images")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [RequestSizeLimit(10 * 1024 * 1024)]
    [ProducesResponseType(typeof(ExamImageDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ExamImageDto>> UploadDraftImage(IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length == 0) return NoImage();

        await using var stream = file.OpenReadStream();
        return Ok(await _exams.UploadImageAsync(new ExamImageUpload(stream, file.FileName, file.Length), ct));
    }

    /// <summary>
    /// Hazır testin suallarını AI ilə oxuyur (<c>written</c> göndərilməsə yazılı cavablı suallar buraxılır — köhnə tətbiqlər); heç nə yaratmır — müəllim yoxlayıb özü saxlayır.
    /// <c>images</c> — səhifə şəkilləri (ən çox 8), <c>text</c> — Word faylının mətni (frontend çıxarır). Fayl saxlanmır.
    /// </summary>
    [HttpPost("ai/import")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [RequestSizeLimit(60 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(ExamImportDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<ExamImportDto>> AiImport(
        [FromForm] List<IFormFile>? images, [FromForm] string? text, [FromForm] bool written = false,
        [FromForm] bool passages = false,
        CancellationToken ct = default)
    {
        var streams = new List<Stream>();
        try
        {
            var uploads = (images ?? new List<IFormFile>()).Select(file =>
            {
                var stream = file.OpenReadStream();
                streams.Add(stream);
                return new KsqUpload(stream, file.ContentType ?? string.Empty, file.Length);
            }).ToList();
            return Ok(await _ai.ReadExamAsync(uploads, text, written, passages, ct));
        }
        finally
        {
            foreach (var stream in streams) await stream.DisposeAsync();
        }
    }

    private BadRequestObjectResult NoImage() => BadRequest(new ApiErrorResponse
    {
        StatusCode = StatusCodes.Status400BadRequest,
        Message = "Şəkil göndərilməlidir.",
        Errors = new Dictionary<string, string[]> { ["file"] = new[] { "Şəkil seçilməyib." } },
        TraceId = HttpContext.TraceIdentifier
    });

    /// <summary>Suallar düzgün cavablarla: müəllifə redaktə, adminə moderasiya üçün.</summary>
    [HttpGet("{id:guid}/content")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [ProducesResponseType(typeof(ExamContentDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ExamContentDto>> Content(Guid id, CancellationToken ct) =>
        Ok(await _exams.GetContentAsync(id, ct));

    /// <summary>
    /// Sınağı kim işləyib, neçə bal yığıb, hansı suala necə cavab verib. Hər müəllim yalnız öz siniflərini
    /// görür; saytdakı hesabı ilə işləyənləri yalnız müəllif və admin.
    /// </summary>
    [HttpGet("{id:guid}/results")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [ProducesResponseType(typeof(ExamResultsDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ExamResultsDto>> Results(Guid id, CancellationToken ct) =>
        Ok(await _exams.GetResultsAsync(id, ct));

    [HttpGet("{id:guid}/classes")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [ProducesResponseType(typeof(IReadOnlyList<ExamClassDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ExamClassDto>>> Classes(Guid id, CancellationToken ct) =>
        Ok(await _exams.GetClassesAsync(id, ct));

    /// <summary>
    /// Sınağı sinfə verir: şagirdlər kodla, hesab açmadan işləyir. Öz sınağını və ya
    /// başqa müəllimin təsdiqlənmiş pulsuz sınağını vermək olar.
    /// </summary>
    [HttpPost("{id:guid}/classes")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [ProducesResponseType(typeof(ExamClassDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ExamClassDto>> CreateClass(Guid id, SaveExamClassRequest request, CancellationToken ct) =>
        Ok(await _exams.CreateClassAsync(id, request, ct));

    [HttpPut("classes/{classId:guid}")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [ProducesResponseType(typeof(ExamClassDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ExamClassDto>> UpdateClass(
        Guid classId, SaveExamClassRequest request, CancellationToken ct) =>
        Ok(await _exams.UpdateClassAsync(classId, request, ct));

    /// <summary>Sinfi nəticələri ilə birlikdə silir.</summary>
    [HttpDelete("classes/{classId:guid}")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteClass(Guid classId, CancellationToken ct)
    {
        await _exams.DeleteClassAsync(classId, ct);
        return NoContent();
    }

    [HttpGet("class-attempts/{attemptId:guid}")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [ProducesResponseType(typeof(ExamResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ExamResultDto>> ClassAttempt(Guid attemptId, CancellationToken ct) =>
        Ok(await _exams.GetClassAttemptResultAsync(attemptId, ct));

    /// <summary>Yazılı cavablara bal: sinfi yaradan müəllim. Faiz yenidən hesablanır.</summary>
    [HttpPut("class-attempts/{attemptId:guid}/grades")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [ProducesResponseType(typeof(ExamResultDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ExamResultDto>> GradeClassAttempt(
        Guid attemptId, GradeExamRequest request, CancellationToken ct) =>
        Ok(await _exams.GradeClassAttemptAsync(attemptId, request, ct));

    /// <summary>Yazılı cavablara bal: sınağın müəllifi və admin. Hamısı yoxlananda keçənə sertifikat verilir.</summary>
    [HttpPut("attempts/{attemptId:guid}/grades")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [ProducesResponseType(typeof(ExamResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExamResultDto>> GradeAttempt(
        Guid attemptId, GradeExamRequest request, CancellationToken ct) =>
        Ok(await _exams.GradeAttemptAsync(attemptId, request, ct));

    /// <summary>Şagirdin cəhdini silir — yenidən başlaya bilər.</summary>
    [HttpDelete("class-attempts/{attemptId:guid}")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteClassAttempt(Guid attemptId, CancellationToken ct)
    {
        await _exams.DeleteClassAttemptAsync(attemptId, ct);
        return NoContent();
    }

    /// <summary>Müəllimin yaratdığı sınaqlar (bütün statuslar daxil).</summary>
    [HttpGet("mine")]
    [Authorize]
    [ProducesResponseType(typeof(IReadOnlyList<ExamDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ExamDto>>> Mine(CancellationToken ct) =>
        Ok(await _exams.GetMineAsync(ct));

    /// <summary>Başqa müəllimlərin hazır sınaqları ki, cari müəllim öz sinfinə verib.</summary>
    [HttpGet("assigned")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [ProducesResponseType(typeof(IReadOnlyList<ExamDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ExamDto>>> Assigned(CancellationToken ct) =>
        Ok(await _exams.GetAssignedAsync(ct));

    /// <summary>Cari istifadəçinin satın aldığı sınaqlar.</summary>
    [HttpGet("purchased")]
    [Authorize]
    [ProducesResponseType(typeof(IReadOnlyList<ExamDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ExamDto>>> Purchased(CancellationToken ct) =>
        Ok(await _exams.GetPurchasedAsync(ct));

    /// <summary>
    /// Sınağı başladır və sualları qaytarır. Vaxt sayğacı server tərəfdə qeyd olunur —
    /// cavabdakı <c>expiresAt</c>/<c>remainingSeconds</c> ilə qurulmalıdır.
    /// Səhifə yenilənsə təkrar çağırış eyni cəhdi davam etdirir, vaxt sıfırlanmır.
    /// </summary>
    [HttpPost("{id:guid}/start")]
    [Authorize]
    [ProducesResponseType(typeof(ExamRunDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExamRunDto>> Start(Guid id, CancellationToken ct) =>
        Ok(await _exams.StartAsync(id, ct));

    /// <summary>
    /// Cavabları təhvil verir və nəticəni qaytarır. Keçid balından yuxarı nəticədə
    /// sertifikat avtomatik verilir. Vaxt bitibsə 409 qaytarılır.
    /// </summary>
    [HttpPost("attempts/{attemptId:guid}/submit")]
    [Authorize]
    [ProducesResponseType(typeof(ExamResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExamResultDto>> Submit(
        Guid attemptId, SubmitExamRequest request, CancellationToken ct) =>
        Ok(await _exams.SubmitAsync(attemptId, request, ct));

    /// <summary>Yazılı cavabın şəkli (dəftərdən), bir suala ən çox 3. Yalnız gedən öz cəhdinə.</summary>
    [HttpPost("attempts/{attemptId:guid}/questions/{questionId:guid}/photos")]
    [Authorize]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [ProducesResponseType(typeof(ExamAnswerPhotoDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ExamAnswerPhotoDto>> AddPhoto(
        Guid attemptId, Guid questionId, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return Ok(await _exams.AddAttemptPhotoAsync(
            attemptId, questionId, new ExamImageUpload(stream, file.FileName, file.Length), ct));
    }

    [HttpDelete("attempts/{attemptId:guid}/photos/{photoId:guid}")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RemovePhoto(Guid attemptId, Guid photoId, CancellationToken ct)
    {
        await _exams.RemoveAttemptPhotoAsync(attemptId, photoId, ct);
        return NoContent();
    }

    /// <summary>Cavab şəklinin özü: cavabı yazan və onu yoxlayan müəllim üçün. Açıq ünvanı yoxdur.</summary>
    [HttpGet("answer-photos/{photoId:guid}")]
    [Authorize]
    [Produces("application/octet-stream")]
    public async Task<IActionResult> AnswerPhoto(Guid photoId, CancellationToken ct)
    {
        var file = await _exams.GetAnswerPhotoAsync(photoId, ct);
        Response.Headers.CacheControl = "no-store";
        return File(file.Content, FilesController.ContentType(file.FileName));
    }

    /// <summary>Tamamlanmış cəhdin nəticəsi — fənn üzrə bal və cavab açarı ilə.</summary>
    [HttpGet("attempts/{attemptId:guid}")]
    [Authorize]
    [ProducesResponseType(typeof(ExamResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExamResultDto>> Result(Guid attemptId, CancellationToken ct) =>
        Ok(await _exams.GetResultAsync(attemptId, ct));

    /// <summary>Cari istifadəçinin bütün sınaq cəhdləri.</summary>
    [HttpGet("attempts/mine")]
    [Authorize]
    [ProducesResponseType(typeof(IReadOnlyList<ExamAttemptSummaryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ExamAttemptSummaryDto>>> MyAttempts(CancellationToken ct) =>
        Ok(await _exams.GetMyAttemptsAsync(ct));
}
