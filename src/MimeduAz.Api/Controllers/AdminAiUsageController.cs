using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MimeduAz.Application.Services;
using MimeduAz.Contracts.Ai;
using MimeduAz.Contracts.Common;
using MimeduAz.Domain.Constants;

namespace MimeduAz.Api.Controllers;

/// <summary>AI xərci və limitləri — yalnız Admin.</summary>
[ApiController]
[Route("api/v1/admin/ai-usage")]
[Authorize(Roles = AppRoles.Admin)]
[Produces("application/json")]
public sealed class AdminAiUsageController : ControllerBase
{
    private readonly IAiQuotaService _quota;

    public AdminAiUsageController(IAiQuotaService quota) => _quota = quota;

    /// <summary>Bu gün / bu həftə / bu ay xərc, funksiyalar və müəllimlər üzrə istifadə, son sorğular.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(AiUsageSummaryDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<AiUsageSummaryDto>> Summary(CancellationToken ct) =>
        Ok(await _quota.GetSummaryAsync(ct));

    /// <summary>Ümumi limitləri və aylıq xərc həddini dəyişir. Yenilənmiş icmalı qaytarır.</summary>
    [HttpPut("limits")]
    [ProducesResponseType(typeof(AiUsageSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AiUsageSummaryDto>> UpdateLimits(UpdateAiLimitsRequest request, CancellationToken ct) =>
        Ok(await _quota.UpdateLimitsAsync(request, ct));

    /// <summary>
    /// Müəllimə əlavə limit verir (e-poçt ilə). Aylıq funksiyada yalnız cari ay üçün, ümumi limitlidə daimi.
    /// </summary>
    [HttpPost("grants")]
    [ProducesResponseType(typeof(AiQuotaDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AiQuotaDto>> Grant(GrantAiQuotaRequest request, CancellationToken ct) =>
        Ok(await _quota.GrantAsync(request, ct));
}
