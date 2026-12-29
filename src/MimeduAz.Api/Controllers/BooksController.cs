using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MimeduAz.Application.Services;
using MimeduAz.Contracts.Books;
using MimeduAz.Domain.Constants;

namespace MimeduAz.Api.Controllers;

/// <summary>Çap kitabları və onların poçtla göndərilməsi. Alış ümumi səbət və checkout ilədir.</summary>
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public sealed class BooksController : ControllerBase
{
    private readonly IBookService _books;

    public BooksController(IBookService books) => _books = books;

    [HttpGet("books")]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyList<BookDto>>> List(CancellationToken ct) =>
        Ok(await _books.GetPublishedAsync(ct));

    [HttpGet("books/{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<BookDto>> GetById(Guid id, CancellationToken ct) =>
        Ok(await _books.GetByIdAsync(id, ct));

    [HttpGet("admin/books")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<IReadOnlyList<BookDto>>> All(CancellationToken ct) =>
        Ok(await _books.GetAllAsync(ct));

    [HttpPost("admin/books")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<BookDto>> Create(SaveBookRequest request, CancellationToken ct) =>
        Ok(await _books.CreateAsync(request, ct));

    [HttpPut("admin/books/{id:guid}")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<BookDto>> Update(Guid id, SaveBookRequest request, CancellationToken ct) =>
        Ok(await _books.UpdateAsync(id, request, ct));

    /// <summary>Yalnız sifarişi olmayan kitab silinir.</summary>
    [HttpDelete("admin/books/{id:guid}")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await _books.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>Kitabın üz qabığını yükləyir (jpg, png, webp; maks. 5 MB).</summary>
    [HttpPost("admin/books/{id:guid}/cover")]
    [Authorize(Roles = AppRoles.Admin)]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult<BookDto>> UploadCover(Guid id, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return Ok(await _books.SetCoverAsync(id, new BookCoverUpload(stream, file.FileName, file.Length), ct));
    }

    [HttpDelete("admin/books/{id:guid}/cover")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<BookDto>> RemoveCover(Guid id, CancellationToken ct) =>
        Ok(await _books.RemoveCoverAsync(id, ct));

    [HttpGet("admin/book-orders")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<IReadOnlyList<BookOrderDto>>> Orders(CancellationToken ct) =>
        Ok(await _books.GetOrdersAsync(ct));

    [HttpPut("admin/book-orders/{id:guid}/shipped")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<BookOrderDto>> MarkShipped(Guid id, ShipBookOrderRequest request, CancellationToken ct) =>
        Ok(await _books.MarkShippedAsync(id, request, ct));

    [HttpDelete("admin/book-orders/{id:guid}/shipped")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<BookOrderDto>> UndoShipped(Guid id, CancellationToken ct) =>
        Ok(await _books.UndoShippedAsync(id, ct));
}
