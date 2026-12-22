namespace MimeduAz.Domain.Constants;

public static class AppRoles
{
    /// <summary>Təlim alan/keçən istifadəçi. Material yükləyə bilmir.</summary>
    public const string Student = "Student";

    /// <summary>Şagirdin bütün imkanları + Resurs Bankına material yükləmək.</summary>
    public const string Teacher = "Teacher";

    /// <summary>
    /// Məktəb şagirdi (22.12.2026-dan "Şagirdəm" seçənlər) — <see cref="Student"/> ilə birlikdə verilir.
    /// Təlim, qovluq və material görmür; sınaqlar və şagirdlərə açılmış linklər açıqdır.
    /// Köhnə <see cref="Student"/> hesablarının çoxu müəllimdir, onlara aid deyil.
    /// Cavablarda rol kimi göndərilmir (köhnə tətbiqlər tanımır) — əvəzində <c>isPupil</c>.
    /// </summary>
    public const string Pupil = "Pupil";

    public const string Admin = "Admin";

    public static readonly string[] All = { Student, Teacher, Pupil, Admin };

    /// <summary>Resurs yükləyə/sata bilən rollar.</summary>
    public const string AuthorRoles = Teacher + "," + Admin;
}

public static class AppDefaults
{
    /// <summary>Bu e-poçt ilə qeydiyyatdan keçən istifadəçi avtomatik Admin rolu alır.</summary>
    public const string AdminEmail = "admin@mimedu.az";
}
