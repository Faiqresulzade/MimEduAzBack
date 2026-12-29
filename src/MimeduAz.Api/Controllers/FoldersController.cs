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
    private readonly IFolderLibraryService _library;

    public FoldersController(IFolderService folders, IFolderLibraryService library)
    {
        _folders = folders;
        _library = library;
    }

    /// <summary>Qovluğun sənədləri (Drive-dan). parent boşdursa kök. Yalnız aktiv üzv və admin.</summary>
    [HttpGet("folders/{id:guid}/library")]
    [Authorize]
    public async Task<ActionResult<FolderLibraryDto>> Library(Guid id, [FromQuery] string? parent, CancellationToken ct) =>
        Ok(await _library.ListAsync(id, parent, ct));

    /// <summary>Faylı müəllimin gizli izi ilə endirir. format: pdf, docx, xlsx, pptx (Google sənədlərində seçim).</summary>
    [HttpGet("folders/{id:guid}/library/{fileId}/download")]
    [Authorize]
    [Produces("application/octet-stream")]
    public async Task<IActionResult> LibraryDownload(Guid id, string fileId, [FromQuery] string? format, CancellationToken ct)
    {
        var file = await _library.DownloadAsync(id, fileId, format, ct);
        Response.Headers.ContentDisposition = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue("attachment")
            { FileNameStar = file.FileName }.ToString();
        Response.Headers.CacheControl = "no-store";
        return File(file.Content, file.ContentType);
    }

    /// <summary>İzli nüsxəni hazırlayır və 10 dəqiqəlik birbaşa link qaytarır (iPhone brauzerləri üçün).</summary>
    [HttpPost("folders/{id:guid}/library/{fileId}/prepare")]
    [Authorize]
    public async Task<ActionResult<FolderLibraryLinkDto>> LibraryPrepare(
        Guid id, string fileId, [FromQuery] string? format, [FromServices] PreparedFiles prepared, CancellationToken ct)
    {
        var file = await _library.DownloadAsync(id, fileId, format, ct);
        var token = await prepared.SaveAsync(file.Content, file.FileName, file.ContentType, ct);
        return Ok(new FolderLibraryLinkDto($"/folders/library/files/{token}", file.FileName));
    }

    /// <summary>Hazır fayl. Giriş tokeni yoxdur: link təsadüfi açardır və tez bitir.</summary>
    [HttpGet("folders/library/files/{token}")]
    [AllowAnonymous]
    [Produces("application/octet-stream")]
    public IActionResult LibraryPrepared(string token, [FromServices] PreparedFiles prepared)
    {
        if (prepared.Open(token) is not { } file)
        {
            return Content("Linkin vaxtı bitib. Qovluğa qayıdıb faylı yenidən seçin.", "text/plain; charset=utf-8");
        }
        Response.Headers.ContentDisposition = new Microsoft.Net.Http.Headers.ContentDispositionHeaderValue("attachment")
            { FileNameStar = file.FileName }.ToString();
        Response.Headers.CacheControl = "no-store";
        return File(file.Content, file.ContentType);
    }

    /// <summary>Drive bağlantısı qurulubmu və qovluğu hansı e-poçtla paylaşmaq lazımdır.</summary>
    [HttpGet("admin/folders/library-status")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<FolderLibraryStatusDto>> LibraryStatus(CancellationToken ct) =>
        Ok(await _library.StatusAsync(ct));

    /// <summary>Yayılmış sənədi yükləyib kimin nüsxəsi olduğunu tapır.</summary>
    [HttpPost("admin/folders/trace")]
    [Authorize(Roles = AppRoles.Admin)]
    [RequestSizeLimit(60 * 1024 * 1024)]
    public async Task<ActionResult<TraceResultDto>> Trace(IFormFile file, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        return Ok(await _library.TraceFileAsync(ms.ToArray(), file.FileName, ct));
    }

    /// <summary>Mətndən (kopyalanmış parça və ya MM-XXXX-XXXX kodu) sahibi tapır.</summary>
    [HttpPost("admin/folders/trace-text")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<TraceResultDto>> TraceText(TraceTextRequest request, CancellationToken ct) =>
        Ok(await _library.TraceTextAsync(request.Text, ct));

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
