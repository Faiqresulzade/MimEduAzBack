namespace MimeduAz.Application.Common.Options;

/// <summary>
/// Müəllim qovluqlarının sənədləri saytdan verilir: backend Drive-ı xidmət hesabı (service account) ilə oxuyur.
/// Production-da env: <c>GoogleDrive__ServiceAccountJson</c> (Google Cloud-dan endirilən JSON açarın tam mətni),
/// istəyə bağlı <c>GoogleDrive__TraceSecret</c> (gizli iz kodunun açarı; yoxdursa Jwt:SecretKey işlədilir).
/// Drive qovluğu xidmət hesabının e-poçtu ilə "Baxan" kimi paylaşılmalıdır.
/// </summary>
public sealed class GoogleDriveOptions
{
    public const string SectionName = "GoogleDrive";

    public string? ServiceAccountJson { get; set; }

    public string? TraceSecret { get; set; }

    /// <summary>Bir faylın maksimal ölçüsü (MB). Render pulsuz planında yaddaş azdır.</summary>
    public int MaxFileMb { get; set; } = 40;

    /// <summary>Kabinet sınaqlarının qovluğu. Cavablar içindədir — yalnız xidmət hesabı ilə paylaşılır.</summary>
    public string? CabinetExamFolderId { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ServiceAccountJson);
}
