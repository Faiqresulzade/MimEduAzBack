using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MimeduAz.Application.Services;
using MimeduAz.Contracts.Common;
using MimeduAz.Contracts.Notifications;
using MimeduAz.Domain.Constants;

namespace MimeduAz.Api.Controllers;

/// <summary>Saytın içindəki bildirişlər və adminin müəllimə yazdığı mesajlar.</summary>
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public sealed class NotificationsController : ControllerBase
{
    private readonly IUserNotificationService _service;

    public NotificationsController(IUserNotificationService service) => _service = service;

    /// <summary>Son 50 bildiriş (ən yenisi birinci).</summary>
    [HttpGet("notifications")]
    [Authorize]
    [ProducesResponseType(typeof(IReadOnlyList<NotificationDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<NotificationDto>>> Mine(CancellationToken ct) =>
        Ok(await _service.GetMineAsync(ct));

    [HttpGet("notifications/unread-count")]
    [Authorize]
    [ProducesResponseType(typeof(UnreadCountDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<UnreadCountDto>> UnreadCount(CancellationToken ct) =>
        Ok(await _service.GetUnreadCountAsync(ct));

    [HttpPost("notifications/read")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        await _service.MarkAllReadAsync(ct);
        return NoContent();
    }

    /// <summary>İstifadəçiyə mesaj (sayt bildirişi və e-poçt).</summary>
    [HttpPost("admin/users/{id:guid}/message")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SendMessage(Guid id, SendMessageRequest request, CancellationToken ct)
    {
        await _service.SendMessageAsync(id, request, ct);
        return NoContent();
    }

    /// <summary>Şifrəsini unutmuş istifadəçi üçün 24 saatlıq birdəfəlik bərpa kodu (admin linki özü göndərir).</summary>
    [HttpPost("admin/users/{id:guid}/password-reset")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(MimeduAz.Contracts.Auth.PasswordResetLinkDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MimeduAz.Contracts.Auth.PasswordResetLinkDto>> PasswordReset(
        Guid id, [FromServices] IPasswordResetService reset, CancellationToken ct) =>
        Ok(await reset.IssueForUserAsync(id, ct));

    /// <summary>Hesab növünü dəyişir (müəllim ↔ şagird). Admin hesabında 400.</summary>
    [HttpPut("admin/users/{id:guid}/account-type")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SetAccountType(
        Guid id, MimeduAz.Contracts.Admin.SetAccountTypeRequest request, [FromServices] IAuthService auth, CancellationToken ct)
    {
        if (request.AccountType is not { } type) return BadRequest();
        await auth.SetAccountTypeAsync(id, type, ct);
        return NoContent();
    }

    /// <summary>Ödənişli satış üçün müəllimdən ixtisas sənədi istəyir (24 saatda bir dəfə).</summary>
    [HttpPost("admin/users/{id:guid}/request-verification")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(SellerStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SellerStatusDto>> RequestVerification(Guid id, CancellationToken ct) =>
        Ok(await _service.RequestVerificationAsync(id, ct));

    /// <summary>Sorğu göndərilmiş və ya sənəd göndərmiş müəllimlərin vəziyyəti.</summary>
    [HttpGet("admin/seller-statuses")]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(typeof(IReadOnlyList<SellerStatusDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<SellerStatusDto>>> SellerStatuses(CancellationToken ct) =>
        Ok(await _service.GetSellerStatusesAsync(ct));
}
