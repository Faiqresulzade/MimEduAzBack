using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MimeduAz.Application.Services;
using MimeduAz.Contracts.Admin;
using MimeduAz.Contracts.Common;
using MimeduAz.Contracts.Exams;
using MimeduAz.Contracts.Orders;
using MimeduAz.Contracts.Resources;
using MimeduAz.Domain.Constants;

namespace MimeduAz.Api.Controllers;

/// <summary>Admin paneli — moderasiya, istifadəçilər və satış statistikası.</summary>
[ApiController]
[Route("api/v1/admin")]
[Authorize(Roles = AppRoles.Admin)]
[Produces("application/json")]
public sealed class AdminController : ControllerBase
{
    private readonly IAdminService _admin;

    public AdminController(IAdminService admin) => _admin = admin;

    /// <summary>
    /// Admin panelinin icmalı: sorğu və xəta sayları, məzmun, təlim və satış göstəriciləri.
    /// </summary>
    [HttpGet("dashboard")]
    [ProducesResponseType(typeof(AdminDashboardDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AdminDashboardDto>> Dashboard(CancellationToken ct) =>
        Ok(await _admin.GetDashboardAsync(ct));

    /// <summary>
    /// Moderasiya növbəsi — təsdiq gözləyən resurslar. Cavabda tam detal gəlir:
    /// video/xarici link və fayl adı da daxil, moderator materialı görmədən qərar verməsin deyə.
    /// </summary>
    [HttpGet("resources/pending")]
    [ProducesResponseType(typeof(IReadOnlyList<ResourceDetailDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ResourceDetailDto>>> PendingResources(CancellationToken ct) =>
        Ok(await _admin.GetPendingResourcesAsync(ct));

    /// <summary>
    /// Resursun faylını brauzerdə açır (PDF birbaşa göstərilir, DOCX/PPTX endirilir).
    /// Moderator gözləyən materialı təsdiqdən əvvəl görə bilsin deyə istənilən statusda işləyir.
    /// </summary>
    [HttpGet("resources/{id:guid}/file")]
    [Produces("application/octet-stream")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ResourceFile(Guid id, CancellationToken ct)
    {
        var file = await _admin.GetResourceFileAsync(id, ct);
        var contentType = FilesController.ContentType(file.FileName);

        // PDF brauzerdə açılsın (inline), digərləri orijinal adla endirilsin.
        var inline = contentType == "application/pdf";
        Response.Headers.ContentDisposition = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue(
            inline ? "inline" : "attachment") { FileNameStar = file.FileName }.ToString();
        Response.Headers.CacheControl = "no-store";
        return File(file.Content, contentType);
    }

    /// <summary>Faylın serverdə olub-olmadığı və birbaşa ünvanı.</summary>
    [HttpGet("resources/{id:guid}/file-info")]
    [ProducesResponseType(typeof(ResourceFileInfoDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ResourceFileInfoDto>> ResourceFileInfo(Guid id, CancellationToken ct) =>
        Ok(await _admin.GetResourceFileInfoAsync(id, ct));

    /// <summary>Resursu təsdiqləyir — Resurs Bankında ictimai görünür.</summary>
    [HttpPost("resources/{id:guid}/approve")]
    [ProducesResponseType(typeof(ResourceDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ResourceDetailDto>> Approve(Guid id, CancellationToken ct) =>
        Ok(await _admin.ApproveResourceAsync(id, ct));

    /// <summary>Resursu rədd edir (opsional səbəblə).</summary>
    [HttpPost("resources/{id:guid}/reject")]
    [ProducesResponseType(typeof(ResourceDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ResourceDetailDto>> Reject(
        Guid id, RejectResourceRequest? request, CancellationToken ct) =>
        Ok(await _admin.RejectResourceAsync(id, request ?? new RejectResourceRequest(), ct));

    /// <summary>Moderasiya növbəsi — təsdiq gözləyən sınaqlar (bölmə və suallarla).</summary>
    [HttpGet("exams/pending")]
    [ProducesResponseType(typeof(IReadOnlyList<ExamDetailDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ExamDetailDto>>> PendingExams(CancellationToken ct) =>
        Ok(await _admin.GetPendingExamsAsync(ct));

    /// <summary>Sınağı təsdiqləyir — kataloqda görünür və satışa çıxır.</summary>
    [HttpPost("exams/{id:guid}/approve")]
    [ProducesResponseType(typeof(ExamDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExamDetailDto>> ApproveExam(Guid id, CancellationToken ct) =>
        Ok(await _admin.ApproveExamAsync(id, ct));

    /// <summary>Sınağı rədd edir (opsional səbəblə).</summary>
    [HttpPost("exams/{id:guid}/reject")]
    [ProducesResponseType(typeof(ExamDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExamDetailDto>> RejectExam(
        Guid id, RejectExamRequest? request, CancellationToken ct) =>
        Ok(await _admin.RejectExamAsync(id, request ?? new RejectExamRequest(), ct));

    /// <summary>Sınağın mənbəyi: başqa müəllimlərin sınaqları ilə üst-üstə düşən suallar.</summary>
    [HttpGet("exams/{id:guid}/origin")]
    public async Task<ActionResult<ExamOriginDto>> ExamOrigin(
        Guid id, [FromServices] IExamRightsService rights, CancellationToken ct) => Ok(await rights.GetOriginAsync(id, ct));

    /// <summary>Baxılmamış şikayətlər.</summary>
    [HttpGet("exam-reports")]
    public async Task<ActionResult<IReadOnlyList<ExamReportDto>>> ExamReports(
        [FromServices] IExamRightsService rights, CancellationToken ct) => Ok(await rights.GetOpenReportsAsync(ct));

    /// <summary>Şikayəti bağlayır; <c>hide=true</c> — sınaq kataloqdan çıxarılır.</summary>
    [HttpPost("exam-reports/{id:guid}/resolve")]
    public async Task<IActionResult> ResolveExamReport(
        Guid id, [FromServices] IExamRightsService rights, [FromQuery] bool hide = false, CancellationToken ct = default)
    {
        await rights.ResolveReportAsync(id, hide, ct);
        return NoContent();
    }

    /// <summary>Müəllimə adi sınaqları satmaq icazəsi verir və ya geri alır.</summary>
    [HttpPut("users/{id:guid}/exam-sales")]
    public async Task<ActionResult<ExamSalePermissionDto>> SetExamSales(
        Guid id, SetExamSalesRequest request, [FromServices] IExamRightsService rights, CancellationToken ct) =>
        Ok(await rights.SetPermissionAsync(id, request.Allowed, ct));

    /// <summary>Bütün istifadəçilər və onların statistikası.</summary>
    [HttpGet("users")]
    [ProducesResponseType(typeof(IReadOnlyList<AdminUserDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<AdminUserDto>>> Users(CancellationToken ct) =>
        Ok(await _admin.GetUsersAsync(ct));

    /// <summary>Satış xülasəsi: GMV, komissiya, müəllif payları və sifariş sayı.</summary>
    [HttpGet("sales")]
    [ProducesResponseType(typeof(SalesSummaryDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<SalesSummaryDto>> Sales(CancellationToken ct) =>
        Ok(await _admin.GetSalesAsync(ct));

    /// <summary>Bütün sifarişlər.</summary>
    [HttpGet("orders")]
    [ProducesResponseType(typeof(IReadOnlyList<OrderDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<OrderDto>>> Orders(CancellationToken ct) =>
        Ok(await _admin.GetOrdersAsync(ct));

    /// <summary>
    /// HTTP audit log-u (bütün request/response qeydləri).
    /// Şifrə və token kimi həssas sahələr yazılarkən maskalanır.
    /// </summary>
    [HttpGet("logs")]
    [ProducesResponseType(typeof(PagedResult<RequestLogDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<RequestLogDto>>> Logs(
        [FromQuery] string? method,
        [FromQuery] string? path,
        [FromQuery] int? statusCode,
        [FromQuery] Guid? userId,
        [FromQuery] bool? onlyErrors,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var query = new RequestLogQuery
        {
            Method = method,
            Path = path,
            StatusCode = statusCode,
            UserId = userId,
            OnlyErrors = onlyErrors,
            From = from,
            To = to,
            Page = page,
            PageSize = pageSize
        };

        return Ok(await _admin.GetRequestLogsAsync(query, ct));
    }
}
