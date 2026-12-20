using MimeduAz.Domain.Entities;

namespace MimeduAz.Application.Services;

/// <summary>
/// Platforma bildirişləri. Bildiriş göndərilə bilməsə heç bir əməliyyat pozulmur —
/// bütün metodlar səssizcə uğursuz olur və yalnız loga yazır.
/// </summary>
public interface INotificationService
{
    /// <summary>
    /// Yeni resurs moderasiya növbəsinə düşəndə bütün adminlərə məktub göndərir.
    /// </summary>
    Task NotifyAdminsOfPendingResourceAsync(Resource resource, CancellationToken ct);

    /// <summary>
    /// Yeni sınaq moderasiya növbəsinə düşəndə bütün adminlərə məktub göndərir.
    /// </summary>
    Task NotifyAdminsOfPendingExamAsync(Exam exam, CancellationToken ct);

    /// <summary>Müəllim ixtisas sənədi göndərəndə adminlərə xəbər verir (sənəd məktuba qoşulmur).</summary>
    Task NotifyAdminsOfPendingVerificationAsync(TeacherVerification verification, CancellationToken ct);

    /// <summary>Təsdiqin nəticəsini müəllimə yazır. <c>User</c> yüklənmiş olmalıdır.</summary>
    void NotifyTeacherOfVerification(TeacherVerification verification);

    /// <summary>Bütün adminlərin zəng nişanına bildiriş yazır.</summary>
    Task NotifyAdminsAsync(string title, string body, string link, CancellationToken ct);

    /// <summary>Sayt bildirişinin e-poçt surəti. <paramref name="path"/> — düymənin saytdaxili ünvanı.</summary>
    void EmailUser(ApplicationUser user, string title, string text, string path);
}
