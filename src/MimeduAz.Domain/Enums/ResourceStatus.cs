namespace MimeduAz.Domain.Enums;

/// <summary>Resursun moderasiya statusu.</summary>
public enum ResourceStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,

    /// <summary>
    /// Müəllif və ya admin silib, amma satışı və ya imtahan nəticəsi var: kataloqda görünmür, satılmır;
    /// alanlar onu açmağa davam edir. Bazada mətn kimi saxlanılır — migration lazım deyil.
    /// </summary>
    Removed = 3
}
