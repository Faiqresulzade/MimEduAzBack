using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using MimeduAz.Application.Common.Interfaces;

namespace MimeduAz.Api.Controllers;

/// <summary>
/// Yüklənmiş faylları (<c>/uploads/...</c>) saxlama xidmətindən (Supabase Storage və ya lokal disk) verir.
/// Ünvan formatı köhnə statik fayllarla eynidir — bazadakı yollar dəyişmir.
/// </summary>
[ApiController]
[Route("uploads")]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class FilesController : ControllerBase
{
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    private readonly IFileStorageService _files;

    public FilesController(IFileStorageService files) => _files = files;

    [HttpGet("{**path}")]
    public async Task<IActionResult> Get(string path, CancellationToken ct)
    {
        Stream stream;
        try
        {
            stream = await _files.GetAsync("uploads/" + path, ct);
        }
        catch (Exception ex) when (ex is FileNotFoundException or UnauthorizedAccessException)
        {
            return NotFound();
        }

        // Ad GUID-lidir, məzmun dəyişmir — brauzer uzun müddət keşləyə bilər.
        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        return File(stream, ContentType(path));
    }

    public static string ContentType(string path) =>
        ContentTypes.TryGetContentType(path, out var type) ? type : "application/octet-stream";
}
