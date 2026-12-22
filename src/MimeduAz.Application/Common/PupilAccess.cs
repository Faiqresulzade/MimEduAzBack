using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Domain.Entities;

namespace MimeduAz.Application.Common;

/// <summary>Şagird hesabının məhdudiyyətləri bir yerdə.</summary>
public static class PupilAccess
{
    public const string Message = "Bu bölmə müəllimlər üçündür. Şagird hesabı ilə sınaqlardan və şagirdlərə açıq linklərdən istifadə edə bilərsiniz.";

    public static bool IsOpenToPupils(this Resource resource) =>
        resource.IsLinkBased && !resource.IsPaid && resource.VisibleToStudents;

    public static void EnsureNotPupil(this ICurrentUserService user)
    {
        if (user.IsPupil) throw new ForbiddenException(Message);
    }

    public static void EnsureCanOpen(this ICurrentUserService user, Resource resource)
    {
        if (!resource.IsOpenToPupils()) user.EnsureNotPupil();
    }
}
