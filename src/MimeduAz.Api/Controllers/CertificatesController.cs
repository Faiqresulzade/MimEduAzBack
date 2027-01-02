using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MimeduAz.Application.Services;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Contracts.Certificates;
using MimeduAz.Contracts.Common;
using MimeduAz.Domain.Constants;

namespace MimeduAz.Api.Controllers;

/// <summary>Sertifikatlar və publik doğrulama.</summary>
[ApiController]
[Route("api/v1/certificates")]
[Produces("application/json")]
public sealed class CertificatesController : ControllerBase
{
    private readonly ICertificateService _certificates;

    public CertificatesController(ICertificateService certificates) => _certificates = certificates;

    /// <summary>Cari istifadəçinin sertifikatları.</summary>
    [HttpGet("mine")]
    [Authorize]
    [ProducesResponseType(typeof(IReadOnlyList<CertificateDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<CertificateDto>>> Mine(CancellationToken ct) =>
        Ok(await _certificates.GetMineAsync(ct));

    /// <summary>
    /// Sertifikatı kod ilə doğrulayır. Publikdir — autentifikasiya tələb olunmur.
    /// Kod tapılmasa da 200 qaytarır, <c>isValid: false</c> ilə.
    /// </summary>
    [HttpGet("verify/{code}")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(CertificateVerificationDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<CertificateVerificationDto>> Verify(string code, CancellationToken ct) =>
        Ok(await _certificates.VerifyAsync(code, ct));

    /// <summary>
    /// Sertifikatın A4 ölçüsündə sənədini endirir. Doğrulama kimi publikdir —
    /// işəgötürən kodu bilirsə sertifikatı yükləyib yoxlaya bilər.
    /// </summary>
    /// <param name="code">Sertifikat kodu, məs. <c>MIM-2026-4417</c>.</param>
    /// <param name="format"><c>png</c> (default) və ya <c>pdf</c>.</param>
    [HttpGet("{code}/download")]
    [AllowAnonymous]
    [Produces("image/png", "application/pdf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Download(
        string code, [FromQuery] string format = "png", CancellationToken ct = default)
    {
        var documentFormat = format.Equals("pdf", StringComparison.OrdinalIgnoreCase)
            ? CertificateDocumentFormat.Pdf
            : CertificateDocumentFormat.Png;

        var document = await _certificates.RenderAsync(code, documentFormat, ct);

        return File(document.Content, document.ContentType, document.FileName);
    }

    /// <summary>Təlim üçün əl ilə sertifikat verir. Yalnız Admin.</summary>
    [HttpPost("issue")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(CertificateDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CertificateDto>> Issue(IssueCertificateRequest request, CancellationToken ct)
    {
        var certificate = await _certificates.IssueAsync(request, ct);
        return Created($"/api/v1/certificates/verify/{certificate.Code}", certificate);
    }

    /// <summary>Verilmiş bütün sertifikatlar (ən yenisi birinci, ən çox 1000).</summary>
    [HttpGet("admin/all")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<IReadOnlyList<AdminCertificateDto>>> All(CancellationToken ct) =>
        Ok(await _certificates.GetAllAsync(ct));

    /// <summary>Möhür və imza yüklənibmi.</summary>
    [HttpGet("admin/seal")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<CertificateSealDto>> Seal(CancellationToken ct) =>
        Ok(await _certificates.GetSealAsync(ct));

    /// <summary>Möhür (<c>stamp</c>) və ya imza (<c>signature</c>) şəklini yükləyir: fonsuz PNG, ən çox 2 MB.</summary>
    [HttpPost("admin/seal/{kind}")]
    [Authorize(Roles = AppRoles.Admin)]
    [RequestSizeLimit(4 * 1024 * 1024)]
    public async Task<ActionResult<CertificateSealDto>> UploadSeal(string kind, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return Ok(await _certificates.SetSealAsync(kind, stream, ct));
    }

    [HttpDelete("admin/seal/{kind}")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<CertificateSealDto>> RemoveSeal(string kind, CancellationToken ct) =>
        Ok(await _certificates.RemoveSealAsync(kind, ct));

    /// <summary>Təlim sertifikatının «nəyə görə» mətni.</summary>
    [HttpGet("admin/trainings/{trainingId:guid}/text")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<TrainingCertificateTextDto>> TrainingText(Guid trainingId, CancellationToken ct) =>
        Ok(await _certificates.GetTrainingTextAsync(trainingId, ct));

    [HttpPut("admin/trainings/{trainingId:guid}/text")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<TrainingCertificateTextDto>> SaveTrainingText(
        Guid trainingId, SaveTrainingCertificateTextRequest request, CancellationToken ct) =>
        Ok(await _certificates.SaveTrainingTextAsync(trainingId, request.Text, ct));

    /// <summary>Nümunə sertifikat (PNG). Göndərilən mətn saxlanmır.</summary>
    [HttpPost("admin/trainings/{trainingId:guid}/preview")]
    [Authorize(Roles = AppRoles.Admin)]
    [Produces("image/png")]
    public async Task<IActionResult> Preview(
        Guid trainingId, SaveTrainingCertificateTextRequest request, CancellationToken ct)
    {
        var document = await _certificates.PreviewAsync(trainingId, request.Text, ct);
        return File(document.Content, document.ContentType);
    }
}
