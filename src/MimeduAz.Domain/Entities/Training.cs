using MimeduAz.Domain.Enums;

namespace MimeduAz.Domain.Entities;

/// <summary>Müəllimlər üçün təlim.</summary>
public class Training
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;
    public TrainingFormat Format { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int DurationHours { get; set; }

    /// <summary>UI-də göstərilən qısa etiket, məs. "2 gün · 8 saat".</summary>
    public string MetaLabel { get; set; } = string.Empty;

    /// <summary>Yer limiti. Yalnız Live formatda məhdud olur, digərlərində null (limitsiz).</summary>
    public int? SeatLimit { get; set; }

    /// <summary>Təlimin posteri (saxlama yolu). İstəyə bağlıdır.</summary>
    public string? PosterPath { get; set; }

    /// <summary>
    /// Posterdə köhnə tarix qalıb: təlim videoyazıya çevrilib və ya arxivdən qaytarılıb, poster isə dəyişməyib.
    /// Poster dəyişəndə, silinəndə və ya admin «Poster düzgündür» deyəndə sönür.
    /// </summary>
    public bool PosterOutdated { get; set; }

    /// <summary>Təlimin keçiriləcəyi günlər (istəyə bağlı). Bir günlük təlimdə EndDate boş ola bilər.</summary>
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }

    /// <summary>
    /// Sertifikatda «nəyə görə» mətni (ad və «təltif edilir» sözündən kənar). Boşdursa hazır mətn yazılır.
    /// </summary>
    public string? CertificateText { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Arxivdə olan təlim ümumi siyahıda görünmür və alınmır. Ona yazılanların dərsləri və
    /// sertifikatları qalır. Keçirilmiş (qeydiyyatı olan) təlimi silmək əvəzinə arxivə çıxarılır.
    /// </summary>
    public bool IsArchived { get; set; }

    public ICollection<TrainingSyllabusItem> SyllabusItems { get; set; } = new List<TrainingSyllabusItem>();
    public ICollection<TrainingLesson> Lessons { get; set; } = new List<TrainingLesson>();
    public ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();
}
