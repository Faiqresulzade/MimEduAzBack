using Microsoft.EntityFrameworkCore;
using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Domain.Constants;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Services;

/// <summary>İstifadəçinin təsdiq vəziyyəti və təsdiqlənmiş fənləri.</summary>
public sealed record FolderTeacher(
    bool IsAdmin, TeacherVerificationStatus? Status, bool VideoChecked, IReadOnlyList<string> Subjects)
{
    public FolderEligibility For(string folderSubject)
    {
        if (IsAdmin)
        {
            return FolderEligibility.Ok;
        }

        return Status switch
        {
            null => FolderEligibility.NotSubmitted,
            TeacherVerificationStatus.Pending => FolderEligibility.Pending,
            TeacherVerificationStatus.Rejected => FolderEligibility.Rejected,
            _ when !Subjects.Contains(folderSubject.Trim(), StringComparer.OrdinalIgnoreCase) =>
                FolderEligibility.WrongSubject,
            _ => VideoChecked ? FolderEligibility.Ok : FolderEligibility.VideoCallNeeded
        };
    }
}

/// <summary>
/// Müəllim qovluğu yalnız diplomu təsdiqlənmiş, video zəngdə yoxlanılmış və həmin fənnin müəllimi üçündür.
/// Alışda, əl ilə giriş veriləndə və hər dəfə qovluq açılanda yoxlanılır — təsdiq ləğv olunsa giriş də bağlanır.
/// </summary>
public static class FolderTeacherRules
{
    public static IReadOnlyList<string> SubjectsOf(TeacherVerification v) =>
        (v.ExtraSubjects ?? string.Empty)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Prepend(v.Subject.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static async Task<Dictionary<Guid, FolderTeacher>> LoadFolderTeachersAsync(
        this IApplicationDbContext db, IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        var ids = userIds.Distinct().ToList();
        var admins = await db.UserRoles
            .Where(ur => ids.Contains(ur.UserId) && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == AppRoles.Admin))
            .Select(ur => ur.UserId)
            .ToListAsync(ct);
        var verifications = await db.TeacherVerifications
            .AsNoTracking()
            .Where(v => ids.Contains(v.UserId))
            .ToDictionaryAsync(v => v.UserId, ct);

        return ids.ToDictionary(
            id => id,
            id => verifications.TryGetValue(id, out var v)
                ? new FolderTeacher(admins.Contains(id), v.Status, v.VideoCheckedAt is not null, SubjectsOf(v))
                : new FolderTeacher(admins.Contains(id), null, false, Array.Empty<string>()));
    }

    public static async Task<FolderTeacher> LoadFolderTeacherAsync(
        this IApplicationDbContext db, Guid userId, CancellationToken ct) =>
        (await db.LoadFolderTeachersAsync(new[] { userId }, ct))[userId];

    public static async Task EnsureFolderTeacherAsync(
        this IApplicationDbContext db, Guid userId, string folderSubject, CancellationToken ct)
    {
        var teacher = await db.LoadFolderTeacherAsync(userId, ct);
        var message = teacher.For(folderSubject) switch
        {
            FolderEligibility.Ok => null,
            FolderEligibility.Pending =>
                "Diplomunuz yoxlanılır. Təsdiqdən sonra qovluğa qoşula bilərsiniz.",
            FolderEligibility.VideoCallNeeded =>
                "Diplomunuz təsdiqlənib. Qovluq qısa video zəngdən sonra açılır, sizinlə əlaqə saxlayacağıq.",
            FolderEligibility.WrongSubject =>
                $"Bu qovluq yalnız {folderSubject} müəllimləri üçündür. Sizin təsdiqlənmiş fənniniz: {string.Join(", ", teacher.Subjects)}.",
            _ => $"Bu qovluq yalnız diplomu təsdiqlənmiş {folderSubject} müəllimləri üçündür. "
                 + "Əvvəlcə müəllim təsdiqindən keçin: mimedu.az → Müəllim paneli → Müəllim təsdiqi."
        };
        if (message is not null)
        {
            throw new ForbiddenException(message);
        }
    }
}
