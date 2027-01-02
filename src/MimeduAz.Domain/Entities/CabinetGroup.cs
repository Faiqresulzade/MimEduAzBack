namespace MimeduAz.Domain.Entities;

/// <summary>
/// Hazırlıq qrupunun kabineti (məs. MİQ kimya): dərs cədvəli, hər dərsin bölmə sınağı və videosu.
/// Yalnız adminin əlavə etdiyi müəllimlər görür.
/// </summary>
public class CabinetGroup
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;

    /// <summary>false — hazırlanır, yalnız admin görür.</summary>
    public bool IsOpen { get; set; }

    /// <summary>Bütün dərslərin ortaq görüş linki (Google Meet). Dərsə az qalmış göstərilir.</summary>
    public string? MeetUrl { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<CabinetLesson> Lessons { get; set; } = new List<CabinetLesson>();
    public ICollection<CabinetMember> Members { get; set; } = new List<CabinetMember>();
}

/// <summary>Kabinetin bir dərsi: bir bölmə, bir sınaq, bir video.</summary>
public class CabinetLesson
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid GroupId { get; set; }
    public CabinetGroup? Group { get; set; }

    public int OrderIndex { get; set; }

    /// <summary>Kimya, Kurikulum.</summary>
    public string Subject { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;

    /// <summary>Dərsin başlama vaxtı (UTC). null — hələ təyin olunmayıb, sınaq da bağlıdır.</summary>
    public DateTime? StartsAt { get; set; }
    public int DurationMinutes { get; set; } = 90;

    /// <summary>Dərsdən sonra qoyulan yazı (YouTube və ya Drive).</summary>
    public string? VideoUrl { get; set; }

    /// <summary>Dərsdən əvvəl verilən sınaq. Kataloqda görünmür, sertifikat vermir.</summary>
    public Guid? ExamId { get; set; }
    public Exam? Exam { get; set; }

    /// <summary>Sınağın gəldiyi Drive faylı. Sınaq çıxarılanda qalır ki, eyni fayl özü geri qayıtmasın.</summary>
    public string? ExamFileId { get; set; }
}

public class CabinetMember
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid GroupId { get; set; }
    public CabinetGroup? Group { get; set; }

    public Guid UserId { get; set; }
    public ApplicationUser? User { get; set; }

    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
}
