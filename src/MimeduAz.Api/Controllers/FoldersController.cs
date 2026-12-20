using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MimeduAz.Application.Services;
using MimeduAz.Contracts.Folders;
using MimeduAz.Domain.Constants;

namespace MimeduAz.Api.Controllers;

/// <summary>Müəllim qovluqları: Drive bazasına müddətli giriş. Alış ümumi səbət və ödənişlə gedir (itemType: Folder).</summary>
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public sealed class FoldersController : ControllerBase
{
    private readonly IFolderService _folders;

    public FoldersController(IFolderService folders) => _folders = folders;

    [HttpGet("folders")]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyList<FolderDto>>> Get(CancellationToken ct) =>
        Ok(await _folders.GetPublishedAsync(ct));

    [HttpGet("folders/mine")]
    [Authorize]
    public async Task<ActionResult<IReadOnlyList<FolderDto>>> Mine(CancellationToken ct) =>
        Ok(await _folders.GetMineAsync(ct));

    /// <summary>Drive linki və əlaqə nömrəsi yalnız girişi aktiv olana qayıdır.</summary>
    [HttpGet("folders/{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<FolderDto>> GetById(Guid id, CancellationToken ct) =>
        Ok(await _folders.GetByIdAsync(id, ct));

    /// <summary>Drive girişi veriləcək Google hesabını dəyişir.</summary>
    [HttpPut("folders/{id:guid}/drive-email")]
    [Authorize]
    public async Task<ActionResult<FolderDto>> UpdateDriveEmail(
        Guid id, UpdateDriveEmailRequest request, CancellationToken ct) =>
        Ok(await _folders.UpdateDriveEmailAsync(id, request, ct));

    [HttpGet("admin/folders")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<IReadOnlyList<AdminFolderDto>>> All(CancellationToken ct) =>
        Ok(await _folders.GetAllAsync(ct));

    [HttpPost("admin/folders")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<AdminFolderDto>> Create(SaveFolderRequest request, CancellationToken ct) =>
        Ok(await _folders.CreateAsync(request, ct));

    [HttpPut("admin/folders/{id:guid}")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<AdminFolderDto>> Update(Guid id, SaveFolderRequest request, CancellationToken ct) =>
        Ok(await _folders.UpdateAsync(id, request, ct));

    /// <summary>Yalnız üzvü və satışı olmayan qovluq silinir.</summary>
    [HttpDelete("admin/folders/{id:guid}")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await _folders.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>Qovluğun posterini yükləyir (jpg, png, webp; maks. 5 MB).</summary>
    [HttpPost("admin/folders/{id:guid}/poster")]
    [Authorize(Roles = AppRoles.Admin)]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult<AdminFolderDto>> UploadPoster(Guid id, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return Ok(await _folders.SetPosterAsync(id, new FolderPosterUpload(stream, file.FileName, file.Length), ct));
    }

    [HttpDelete("admin/folders/{id:guid}/poster")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<AdminFolderDto>> RemovePoster(Guid id, CancellationToken ct) =>
        Ok(await _folders.RemovePosterAsync(id, ct));

    /// <summary>Üzvlər və qovluğu səbətinə atıb hələ ödəməyənlər.</summary>
    [HttpGet("admin/folders/{id:guid}/members")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<FolderMembersDto>> Members(Guid id, CancellationToken ct) =>
        Ok(await _folders.GetMembersAsync(id, ct));

    /// <summary>E-poçta görə əl ilə giriş verir və ya mövcud girişi uzadır.</summary>
    [HttpPost("admin/folders/{id:guid}/members")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<FolderMembersDto>> Grant(Guid id, GrantFolderRequest request, CancellationToken ct)
    {
        await _folders.GrantAsync(id, request, ct);
        return Ok(await _folders.GetMembersAsync(id, ct));
    }

    [HttpDelete("admin/folders/{id:guid}/members/{membershipId:guid}")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> RemoveMember(Guid id, Guid membershipId, CancellationToken ct)
    {
        await _folders.RemoveMemberAsync(id, membershipId, ct);
        return NoContent();
    }
}
