using MimeduAz.Application.Common.Exceptions;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Application.Common;

/// <summary>Şagird hesabının məhdudiyyətləri bir yerdə.</summary>
public static class PupilAccess
{
    public const string Message = "Bu bölmə müəllimlər üçündür. Şagird hesabı ilə sınaqlardan, kitablardan və şagirdlərə açıq linklərdən istifadə edə bilərsiniz.";

    /// <summary>Şagird yalnız sınaq və çap kitabı ala bilər.</summary>
    public static bool PupilCanBuy(CatalogItemType type) => type is CatalogItemType.Exam or CatalogItemType.Book;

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
