using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MimeduAz.Application.Services;
using MimeduAz.Contracts.Common;
using MimeduAz.Contracts.Exams;

namespace MimeduAz.Api.Controllers;

/// <summary>
/// Şagird tərəfi: sinif kodu ilə sınaq, hesabsız. Cəhdə yalnız başlayanda verilən gizli açarla baxılır.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/v1/class-exams")]
[Produces("application/json")]
public sealed class ClassExamsController : ControllerBase
{
    private readonly IExamService _exams;

    public ClassExamsController(IExamService exams) => _exams = exams;

    [HttpGet("{code}")]
    [ProducesResponseType(typeof(ClassExamDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClassExamDto>> Get(string code, CancellationToken ct) =>
        Ok(await _exams.GetClassExamAsync(code, ct));

    /// <summary>Adla başlayır. Eyni adla ikinci dəfə başlamaq olmur (409).</summary>
    [HttpPost("{code}/start")]
    [ProducesResponseType(typeof(ClassAttemptDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ClassAttemptDto>> Start(
        string code, StartClassExamRequest request, CancellationToken ct) =>
        Ok(await _exams.StartClassExamAsync(code, request, ct));

    /// <summary>Səhifə yenilənəndə: gedən sınaq və ya nəticə.</summary>
    [HttpGet("attempts/{token:guid}")]
    [ProducesResponseType(typeof(ClassAttemptDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClassAttemptDto>> Attempt(Guid token, CancellationToken ct) =>
        Ok(await _exams.GetClassAttemptAsync(token, ct));

    /// <summary>Aralıq saxlama — internet kəsilsə cavablar itmir.</summary>
    [HttpPut("attempts/{token:guid}/answers")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Save(Guid token, SubmitExamRequest request, CancellationToken ct)
    {
        await _exams.SaveClassAnswersAsync(token, request, ct);
        return NoContent();
    }

    /// <summary>Yazılı cavabın şəkli (dəftərdən), bir suala ən çox 3.</summary>
    [HttpPost("attempts/{token:guid}/questions/{questionId:guid}/photos")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [ProducesResponseType(typeof(ExamAnswerPhotoDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ExamAnswerPhotoDto>> AddPhoto(
        Guid token, Guid questionId, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return Ok(await _exams.AddClassPhotoAsync(
            token, questionId, new ExamImageUpload(stream, file.FileName, file.Length), ct));
    }

    [HttpDelete("attempts/{token:guid}/photos/{photoId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RemovePhoto(Guid token, Guid photoId, CancellationToken ct)
    {
        await _exams.RemoveClassPhotoAsync(token, photoId, ct);
        return NoContent();
    }

    [HttpGet("attempts/{token:guid}/photos/{photoId:guid}")]
    [Produces("application/octet-stream")]
    public async Task<IActionResult> Photo(Guid token, Guid photoId, CancellationToken ct)
    {
        var file = await _exams.GetClassPhotoAsync(token, photoId, ct);
        Response.Headers.CacheControl = "no-store";
        return File(file.Content, FilesController.ContentType(file.FileName));
    }

    [HttpPost("attempts/{token:guid}/submit")]
    [ProducesResponseType(typeof(ClassAttemptDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ClassAttemptDto>> Submit(Guid token, SubmitExamRequest request, CancellationToken ct) =>
        Ok(await _exams.SubmitClassAttemptAsync(token, request, ct));
}
