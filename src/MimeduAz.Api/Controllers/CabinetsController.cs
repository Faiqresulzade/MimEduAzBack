using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MimeduAz.Application.Services;
using MimeduAz.Contracts.Cabinets;
using MimeduAz.Contracts.Exams;
using MimeduAz.Domain.Constants;

namespace MimeduAz.Api.Controllers;

/// <summary>Hazırlıq qrupunun kabineti: cədvəl, bölmə sınaqları, videolar, nəticələr.</summary>
[ApiController]
[Route("api/v1/cabinets")]
[Authorize]
[Produces("application/json")]
public sealed class CabinetsController : ControllerBase
{
    private readonly ICabinetService _cabinets;

    public CabinetsController(ICabinetService cabinets) => _cabinets = cabinets;

    /// <summary>Müəllimin açıq kabinetləri; admin hamısını görür.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CabinetSummaryDto>>> Mine(CancellationToken ct) =>
        Ok(await _cabinets.GetMineAsync(ct));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<CabinetDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await _cabinets.GetAsync(id, ct));

    [HttpPost]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<CabinetDto>> Create(SaveCabinetRequest request, CancellationToken ct) =>
        Ok(await _cabinets.CreateAsync(request, ct));

    [HttpPut("{id:guid}")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<CabinetDto>> Update(Guid id, SaveCabinetRequest request, CancellationToken ct) =>
        Ok(await _cabinets.UpdateAsync(id, request, ct));

    [HttpPut("{id:guid}/lessons")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<CabinetDto>> SaveLessons(
        Guid id, SaveCabinetLessonsRequest request, CancellationToken ct) =>
        Ok(await _cabinets.SaveLessonsAsync(id, request, ct));

    [HttpPost("{id:guid}/lessons/{lessonId:guid}/exam")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<CabinetDto>> SetExam(
        Guid id, Guid lessonId, CreateExamRequest request, CancellationToken ct) =>
        Ok(await _cabinets.SetExamAsync(id, lessonId, request, ct));

    [HttpDelete("{id:guid}/lessons/{lessonId:guid}/exam")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<CabinetDto>> RemoveExam(Guid id, Guid lessonId, CancellationToken ct) =>
        Ok(await _cabinets.RemoveExamAsync(id, lessonId, ct));

    /// <summary>Drive qovluğunu gözləmədən indi yoxlayır.</summary>
    [HttpPost("exams/import")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<CabinetImportDto>> ImportExams(
        [FromServices] ICabinetExamImporter importer, CancellationToken ct) =>
        Ok(await importer.ImportAsync(force: true, ct));

    [HttpGet("{id:guid}/members")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<IReadOnlyList<CabinetMemberDto>>> Members(Guid id, CancellationToken ct) =>
        Ok(await _cabinets.GetMembersAsync(id, ct));

    [HttpPost("{id:guid}/members")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<ActionResult<IReadOnlyList<CabinetMemberDto>>> AddMember(
        Guid id, AddCabinetMemberRequest request, CancellationToken ct) =>
        Ok(await _cabinets.AddMemberAsync(id, request.Email, ct));

    [HttpDelete("{id:guid}/members/{memberId:guid}")]
    [Authorize(Roles = AppRoles.Admin)]
    public async Task<IActionResult> RemoveMember(Guid id, Guid memberId, CancellationToken ct)
    {
        await _cabinets.RemoveMemberAsync(id, memberId, ct);
        return NoContent();
    }
}
