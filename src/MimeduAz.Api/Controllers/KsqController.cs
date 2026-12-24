using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MimeduAz.Application.Services;
using MimeduAz.Contracts.Ai;
using MimeduAz.Contracts.Common;
using MimeduAz.Contracts.Ksq;
using MimeduAz.Domain.Constants;

namespace MimeduAz.Api.Controllers;

/// <summary>
/// KSQ cavab kartı yoxlaması: açar (testlər), AI ilə kart oxuma və nəticələr.
/// Hər müəllim yalnız öz testlərini və nəticələrini görür.
/// </summary>
[ApiController]
[Route("api/v1/ksq")]
[Authorize(Roles = AppRoles.AuthorRoles)]
[Produces("application/json")]
public sealed class KsqController : ControllerBase
{
    private readonly IKsqService _ksq;
    private readonly IKsqAiService _ai;
    private readonly IAiQuotaService _quota;

    public KsqController(IKsqService ksq, IKsqAiService ai, IAiQuotaService quota)
    {
        _ksq = ksq;
        _ai = ai;
        _quota = quota;
    }

    /// <summary>
    /// Müəllimin AI limitləri: hər funksiya üzrə limit, istifadə və qalan say;
    /// saytın gündəlik ümumi limiti dolubsa <c>globalPaused</c>.
    /// </summary>
    [HttpGet("ai/quota")]
    [ProducesResponseType(typeof(AiQuotaDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AiQuotaDto>> Quota(CancellationToken ct) =>
        Ok(await _quota.GetMyQuotaAsync(ct));

    // ------------------------------------------------------------ Testlər

    /// <summary>Saxlanmış testlər (yaradılma sırası ilə).</summary>
    [HttpGet("tests")]
    [ProducesResponseType(typeof(IReadOnlyList<KsqTestDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<KsqTestDto>>> GetTests(CancellationToken ct) =>
        Ok(await _ksq.GetTestsAsync(ct));

    [HttpPost("tests")]
    [ProducesResponseType(typeof(KsqTestDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<KsqTestDto>> CreateTest(SaveKsqTestRequest request, CancellationToken ct) =>
        Ok(await _ksq.CreateTestAsync(request, ct));

    [HttpPut("tests/{id:guid}")]
    [ProducesResponseType(typeof(KsqTestDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<KsqTestDto>> UpdateTest(
        Guid id, SaveKsqTestRequest request, CancellationToken ct) =>
        Ok(await _ksq.UpdateTestAsync(id, request, ct));

    /// <summary>Testi və onun bütün nəticələrini silir.</summary>
    [HttpDelete("tests/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteTest(Guid id, CancellationToken ct)
    {
        await _ksq.DeleteTestAsync(id, ct);
        return NoContent();
    }

    // ------------------------------------------------------------ Nəticələr

    /// <summary>Nəticələr (ən yenisi birinci) və filtr üçün siniflər.</summary>
    [HttpGet("results")]
    [ProducesResponseType(typeof(KsqResultListDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<KsqResultListDto>> GetResults(
        [FromQuery] Guid? testId, [FromQuery] string? sinif, CancellationToken ct) =>
        Ok(await _ksq.GetResultsAsync(testId, sinif, ct));

    /// <summary>Bir nəticəni saxlayır. Bal serverdə açara görə hesablanır.</summary>
    [HttpPost("results")]
    [ProducesResponseType(typeof(KsqResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<KsqResultDto>> SaveResult(SaveKsqResultRequest request, CancellationToken ct) =>
        Ok(await _ksq.SaveResultAsync(request, ct));

    /// <summary>"Hamısını saxla" — hamısı ya saxlanır, ya heç biri.</summary>
    [HttpPost("results/bulk")]
    [ProducesResponseType(typeof(IReadOnlyList<KsqResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<KsqResultDto>>> SaveResults(
        SaveKsqResultsBulkRequest request, CancellationToken ct) =>
        Ok(await _ksq.SaveResultsAsync(request, ct));

    [HttpDelete("results/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteResult(Guid id, CancellationToken ct)
    {
        await _ksq.DeleteResultAsync(id, ct);
        return NoContent();
    }

    /// <summary>Testin sinif yazılmamış nəticələrini verilən sinfə aid edir.</summary>
    [HttpPost("results/assign-class")]
    [ProducesResponseType(typeof(AssignKsqClassResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AssignKsqClassResultDto>> AssignClass(
        AssignKsqClassRequest request, CancellationToken ct) =>
        Ok(await _ksq.AssignClassAsync(request, ct));

    // ------------------------------------------------------------ Təhlil üçün profil

    /// <summary>Məktəb, müəllim və siniflərdəki şagird sayı (KSQ təhlili sənədi üçün).</summary>
    [HttpGet("profile")]
    [ProducesResponseType(typeof(KsqProfileDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<KsqProfileDto>> GetProfile(CancellationToken ct) =>
        Ok(await _ksq.GetProfileAsync(ct));

    [HttpPut("profile")]
    [ProducesResponseType(typeof(KsqProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<KsqProfileDto>> SaveProfile(SaveKsqProfileRequest request, CancellationToken ct) =>
        Ok(await _ksq.SaveProfileAsync(request, ct));

    // ------------------------------------------------------------ AI köməkçiləri
    // Hamısı multipart: "images" (0..10 şəkil) + sahələr. Cavab — modelin JSON obyekti.
    // Limit kart oxuma ilə ortaqdır (429). Şəkillər saxlanmır.

    /// <summary>
    /// Açarı sənəddən çıxarır. <c>mode=extract</c> — sənəddəki açarı oxu; <c>mode=solve</c> — sualları həll et.
    /// <c>text</c> — Word faylının mətni (frontend çıxarır), istəyə bağlı.
    /// </summary>
    [HttpPost("ai/key")]
    [RequestSizeLimit(60 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> AiKey(
        [FromForm] string? mode, [FromForm] List<IFormFile>? images, [FromForm] string? text, CancellationToken ct) =>
        await WithUploads(images, uploads => _ai.ExtractKeyAsync(mode ?? string.Empty, uploads, text, ct));

    /// <summary>Açıq sualın meyar cədvəlini şəkildən oxuyur.</summary>
    [HttpPost("ai/criteria")]
    [RequestSizeLimit(60 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> AiCriteria(
        [FromForm] List<IFormFile>? images, [FromForm] int questionNo, [FromForm] decimal maxPoints, CancellationToken ct) =>
        await WithUploads(images, uploads => _ai.ReadCriteriaAsync(uploads, questionNo, maxPoints, ct));

    /// <summary>Şagirdin açıq suala yazdığı cavabı meyara görə ballayır.</summary>
    [HttpPost("ai/grade")]
    [RequestSizeLimit(60 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> AiGrade(
        [FromForm] List<IFormFile>? images,
        [FromForm] int questionNo,
        [FromForm] decimal maxPoints,
        [FromForm] string? sual,
        [FromForm] string? meyar,
        [FromForm] string? cavab,
        CancellationToken ct) =>
        await WithUploads(images, uploads =>
            _ai.GradeOpenAsync(uploads, new KsqGradeInput(questionNo, maxPoints, sual, meyar ?? string.Empty, cavab), ct));

    /// <summary>Sualların yanındakı standart kodlarını KSQ vərəqindən (şəkil və ya Word mətni) oxuyur.</summary>
    [HttpPost("ai/standards")]
    [RequestSizeLimit(60 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> AiStandards(
        [FromForm] List<IFormFile>? images, [FromForm] string? text, CancellationToken ct) =>
        await WithUploads(images, uploads => _ai.ReadStandardsAsync(uploads, text, ct));

    /// <summary>
    /// Müəllimin özü yoxladığı sinfin siyahısını (əl yazısı, çap, ekran şəkli) oxuyur: kim hansı sualı səhv edib.
    /// Heç nə saxlanmır — müəllim yoxlayıb təsdiqləyir.
    /// </summary>
    [HttpPost("ai/class-results")]
    [RequestSizeLimit(60 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> AiClassResults(
        [FromForm] List<IFormFile>? images, [FromForm] int closedCount, [FromForm] int openCount, CancellationToken ct) =>
        await WithUploads(images, uploads => _ai.ReadClassResultsAsync(uploads, closedCount, openCount, ct));

    private async Task<IActionResult> WithUploads(
        List<IFormFile>? images, Func<IReadOnlyList<KsqUpload>, Task<string>> run)
    {
        var files = images ?? new List<IFormFile>();
        var streams = new List<Stream>();
        try
        {
            var uploads = new List<KsqUpload>(files.Count);
            foreach (var file in files)
            {
                var stream = file.OpenReadStream();
                streams.Add(stream);
                uploads.Add(new KsqUpload(stream, file.ContentType ?? string.Empty, file.Length));
            }

            var json = await run(uploads);
            return Content(json, "application/json");
        }
        finally
        {
            foreach (var stream in streams)
            {
                await stream.DisposeAsync();
            }
        }
    }

    // ------------------------------------------------------------ Kart oxuma

    /// <summary>
    /// Kart şəklini AI ilə oxuyur (multipart: <c>image</c>, <c>closedCount</c>, <c>openCount</c>).
    /// Şəkil saxlanmır. Limit: dəqiqədə 20, sutkada 500 şəkil (429).
    /// </summary>
    [HttpPost("scan")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(KsqScanResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status504GatewayTimeout)]
    public async Task<ActionResult<KsqScanResultDto>> Scan(
        IFormFile image, [FromForm] int closedCount, [FromForm] int openCount, CancellationToken ct)
    {
        if (image is null || image.Length == 0)
        {
            return BadRequest(new ApiErrorResponse
            {
                StatusCode = StatusCodes.Status400BadRequest,
                Message = "Şəkil göndərilməlidir.",
                Errors = new Dictionary<string, string[]> { ["image"] = new[] { "Şəkil seçilməyib." } },
                TraceId = HttpContext.TraceIdentifier
            });
        }

        await using var stream = image.OpenReadStream();
        return Ok(await _ksq.ScanAsync(stream, image.ContentType, image.Length, closedCount, openCount, ct));
    }
}
