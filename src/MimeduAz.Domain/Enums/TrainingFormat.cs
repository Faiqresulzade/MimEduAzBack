namespace MimeduAz.Domain.Enums;

/// <summary>Təlimin keçirilmə formatı.</summary>
public enum TrainingFormat
{
    Live = 0,
    Online = 1,
    Video = 2,

    /// <summary>Əyani və onlayn birlikdə — iştirakçı istənilən yolla qoşula bilər.</summary>
    Hybrid = 3
}
