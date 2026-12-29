namespace MimeduAz.Contracts.Folders;

/// <summary>
/// Qovluğun saytdakı sənədləri (Drive-dan oxunur). Endirilən hər nüsxəyə müəllimin gizli izi qoyulur.
/// </summary>
public sealed record FolderLibraryDto(
    /// <summary>false — Drive bağlantısı qurulmayıb və ya qovluğun Drive linki yoxdur.</summary>
    bool Available,
    string? Message,
    /// <summary>Kökdən cari qovluğa qədər yol (kökün özü daxil).</summary>
    IReadOnlyList<FolderLibraryCrumbDto> Path,
    IReadOnlyList<FolderLibraryItemDto> Items);

public sealed record FolderLibraryCrumbDto(string Id, string Name);

public sealed record FolderLibraryItemDto(
    string Id,
    string Name,
    bool IsFolder,
    /// <summary>Endirmə formatları: "pdf", "docx", "xlsx", "pptx". Boşdursa fayl saytdan verilmir.</summary>
    IReadOnlyList<string> Formats,
    long? Size,
    DateTime? ModifiedAt);

/// <summary>Endiriləcək hazır (izli) fayl.</summary>
public sealed record FolderLibraryFile(byte[] Content, string FileName, string ContentType);

/// <summary>Admin: yayılmış sənədin kimə məxsus olduğu.</summary>
public sealed record TraceResultDto(
    bool Found,
    string? Code,
    string? Where,
    Guid? UserId,
    string? FullName,
    string? Email,
    string? Phone,
    IReadOnlyList<string> Folders,
    string Message);

public sealed class TraceTextRequest
{
    public string Text { get; set; } = string.Empty;
}

/// <summary>Admin üçün: Drive bağlantısının vəziyyəti və qovluğu kimlə paylaşmaq lazımdır.</summary>
public sealed record FolderLibraryStatusDto(
    bool Configured,
    string? ServiceAccountEmail,
    /// <summary>Drive niyə bağlanmayıb (açar yoxdur, səhv köçürülüb). Bağlıdırsa null.</summary>
    string? Problem,
    IReadOnlyList<FolderDriveCheckDto> Folders);

/// <summary>Bir müəllim qovluğunun Drive-da oxunub-oxunmadığı.</summary>
public sealed record FolderDriveCheckDto(Guid FolderId, string Name, bool Ok, string Message);

/// <summary>Hazır faylın 10 dəqiqəlik birbaşa linki (API ünvanına nisbi).</summary>
public sealed record FolderLibraryLinkDto(string Path, string FileName);
