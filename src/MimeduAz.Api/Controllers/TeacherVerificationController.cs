using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MimeduAz.Application.Services;
using MimeduAz.Contracts.Common;
using MimeduAz.Contracts.Resources;
using MimeduAz.Contracts.Verification;
using MimeduAz.Domain.Constants;

namespace MimeduAz.Api.Controllers;

/// <summary>Müəllimin ixtisas təsdiqi: müəllim sənəd göndərir, admin baxıb qərar verir.</summary>
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public sealed class TeacherVerificationController : ControllerBase
{
    private readonly ITeacherVerificationService _service;

    public TeacherVerificationController(ITeacherVerificationService service) => _service = service;

    /// <summary>Öz müraciətim. Göndərilməyibsə 204.</summary>
    [HttpGet("verification/mine")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [ProducesResponseType(typeof(TeacherVerificationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult<TeacherVerificationDto>> Mine(CancellationToken ct) =>
        await _service.GetMineAsync(ct) is { } item ? Ok(item) : NoContent();

    /// <summary>Sənəd göndərir (multipart; JPG, PNG, WEBP, PDF; maks. 10 MB). Rədd ediləndən sonra təkrar olar.</summary>
    [HttpPost("verification")]
    [Authorize(Roles = AppRoles.AuthorRoles)]
    [RequestSizeLimit(11 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(TeacherVerificationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TeacherVerificationDto>> Submit(
        [FromForm] SubmitTeacherVerificationRequest request, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return Ok(await _service.SubmitAsync(
            request, new ResourceFileUpload(stream, file.FileName, file.Length, file.ContentType), ct));
    }

    /// <summary>Bütün müraciətlər (gözləyənlər əvvəldə).</summary>
    [HttpGet("admin/verifications")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(IReadOnlyList<AdminTeacherVerificationDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AdminTeacherVerificationDto>>> All(CancellationToken ct) =>
        Ok(await _service.GetAllAsync(ct));

    /// <summary>Sənədin özü — yalnız admin və yalnız qərara qədər.</summary>
    [HttpGet("admin/verifications/{id:guid}/file")]
    [Authorize(Roles = AppRoles.Admin)]
    [Produces("application/octet-stream")]
    public async Task<IActionResult> Document(Guid id, CancellationToken ct)
    {
        var file = await _service.GetDocumentAsync(id, ct);
        Response.Headers.CacheControl = "no-store";
        return File(file.Content, FilesController.ContentType(file.FileName));
    }

    [HttpPost("admin/verifications/{id:guid}/approve")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(AdminTeacherVerificationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AdminTeacherVerificationDto>> Approve(Guid id, CancellationToken ct) =>
        Ok(await _service.ApproveAsync(id, ct));

    /// <summary>Əlavə fənlər: diplomda ikinci ixtisas varsa, həmin fənnin qovluğu da açılsın.</summary>
    [HttpPut("admin/verifications/{id:guid}/subjects")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<AdminTeacherVerificationDto>> UpdateSubjects(
        Guid id, UpdateVerificationSubjectsRequest request, CancellationToken ct) =>
        Ok(await _service.UpdateSubjectsAsync(id, request, ct));

    /// <summary>Video zəng qeydi: onsuz müəllim qovluğu açılmır.</summary>
    [HttpPut("admin/verifications/{id:guid}/video-check")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<AdminTeacherVerificationDto>> VideoCheck(
        Guid id, VideoCheckRequest request, CancellationToken ct) =>
        Ok(await _service.SetVideoCheckAsync(id, request.Done, ct));

    /// <summary>Rədd edir (səbəb məcburidir) və ya əvvəl verilmiş təsdiqi ləğv edir.</summary>
    [HttpPost("admin/verifications/{id:guid}/reject")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(AdminTeacherVerificationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AdminTeacherVerificationDto>> Reject(
        Guid id, RejectTeacherVerificationRequest request, CancellationToken ct) =>
        Ok(await _service.RejectAsync(id, request.Reason, ct));
}
