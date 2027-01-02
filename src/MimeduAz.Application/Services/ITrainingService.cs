using MimeduAz.Contracts.Trainings;

namespace MimeduAz.Application.Services;

public interface ITrainingService
{
    Task<IReadOnlyList<TrainingDto>> GetAsync(CancellationToken ct);
    Task<TrainingDetailDto> GetByIdAsync(Guid id, CancellationToken ct);
    Task<TrainingDetailDto> CreateAsync(CreateTrainingRequest request, CancellationToken ct);
    /// <summary>Təlimin məlumatlarını yeniləyir. Yalnız Admin.</summary>
    Task<TrainingDetailDto> UpdateAsync(Guid id, UpdateTrainingRequest request, CancellationToken ct);

    /// <summary>
    /// Təlimi silir. Qeydiyyatı olan təlim silinmir - əks halda istifadəçilərin
    /// aldığı məzmun və sertifikat tarixçəsi arxasınca silinərdi.
    /// </summary>
    Task DeleteAsync(Guid id, CancellationToken ct);

    /// <summary>Təlimi arxivə çıxarır və ya arxivdən qaytarır. Yalnız Admin.</summary>
    Task<TrainingDetailDto> SetArchivedAsync(Guid id, bool archived, CancellationToken ct);

    /// <summary>
    /// Bir daha keçirilməyəcək təlimi videoyazıya çevirir: arxivdən çıxır, formatı Video olur, yer limiti
    /// götürülür, videoyazı dərs kimi əlavə olunur. Yazılmış olanlar ona pulsuz baxır. Yalnız Admin.
    /// </summary>
    Task<TrainingDetailDto> PublishRecordingAsync(Guid id, PublishRecordingRequest request, CancellationToken ct);

    /// <summary>Təlimə yazılanların siyahısı (ən yenisi əvvəldə). Yalnız Admin.</summary>
    Task<IReadOnlyList<TrainingEnrollmentDto>> GetEnrollmentsAsync(Guid id, CancellationToken ct);

    /// <summary>Müəllimləri e-poçtla əl ilə yazır (ödəniş saytdan kənar alınıb). Yer limiti tətbiq olunmur. Yalnız Admin.</summary>
    Task<AddEnrollmentsResultDto> AddEnrollmentsAsync(Guid id, AddEnrollmentsRequest request, CancellationToken ct);

    /// <summary>Təlimi səbətə atıb hələ almayanlar. Yalnız Admin.</summary>
    Task<IReadOnlyList<TrainingCartInterestDto>> GetCartInterestAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// Bir qeydiyyatı silir (məs. sınaq qeydiyyatı). Dərs irəliləyişi də silinir;
    /// verilmiş sertifikata toxunulmur. Yalnız Admin.
    /// </summary>
    Task RemoveEnrollmentAsync(Guid id, Guid enrollmentId, CancellationToken ct);

    /// <summary>Yazılan müəllim Drive videolarına baxacağı Gmail-i yazır; adminə bildiriş gedir.</summary>
    Task<TrainingLessonsDto> SetDriveEmailAsync(Guid trainingId, string email, CancellationToken ct);

    /// <summary>Admin videonu Drive-da paylaşıb (və ya girişi geri alıb). Yalnız Admin.</summary>
    Task SetDriveAccessAsync(Guid trainingId, Guid enrollmentId, bool granted, CancellationToken ct);

    /// <summary>Posteri yükləyir (köhnəsi varsa əvəz olunur). Yalnız Admin.</summary>
    Task<TrainingDetailDto> SetPosterAsync(Guid id, TrainingPosterUpload poster, CancellationToken ct);

    /// <summary>Posteri silir. Yalnız Admin.</summary>
    Task<TrainingDetailDto> RemovePosterAsync(Guid id, CancellationToken ct);

    /// <summary>Admin baxıb: posterdə köhnə tarix yoxdur, xatırlatma sönsün.</summary>
    Task<TrainingDetailDto> KeepPosterAsync(Guid id, CancellationToken ct);

    Task<IReadOnlyList<MyTrainingDto>> GetMineAsync(CancellationToken ct);

    /// <summary>
    /// Təlimin dərsləri və istifadəçinin irəliləyişi.
    /// Video linkləri yalnız təlimə yazılmış istifadəçiyə (və adminə) qaytarılır.
    /// </summary>
    Task<TrainingLessonsDto> GetLessonsAsync(Guid trainingId, CancellationToken ct);

    /// <summary>
    /// Dərsi tamamlanmış/tamamlanmamış işarələyir və irəliləyişi yenidən hesablayır.
    /// Bütün dərslər bitəndə təlim tamamlanmış sayılır və sertifikat avtomatik verilir.
    /// </summary>
    Task<LessonProgressDto> SetLessonCompletionAsync(
        Guid trainingId, Guid lessonId, bool isCompleted, CancellationToken ct);

    /// <summary>Təlimə dərs əlavə edir və ya hamısını əvəz edir. Yalnız Admin.</summary>
    Task<TrainingLessonsDto> SaveLessonsAsync(
        Guid trainingId, SaveTrainingLessonsRequest request, CancellationToken ct);
}
