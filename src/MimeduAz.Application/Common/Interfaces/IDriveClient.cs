namespace MimeduAz.Application.Common.Interfaces;

/// <summary>Drive-da fayl və ya qovluq. Qısayolda (shortcut) Target* sahələri hədəfi göstərir.</summary>
public sealed record DriveItem(
    string Id,
    string Name,
    string MimeType,
    long? Size,
    IReadOnlyList<string> Parents,
    DateTime? ModifiedTime,
    string? TargetId = null,
    string? TargetMimeType = null)
{
    public const string FolderMime = "application/vnd.google-apps.folder";
    public const string ShortcutMime = "application/vnd.google-apps.shortcut";

    public bool IsShortcut => MimeType == ShortcutMime;

    /// <summary>Qısayoldursa hədəfin növü, deyilsə özünün.</summary>
    public string EffectiveMime => IsShortcut ? TargetMimeType ?? MimeType : MimeType;
    public string EffectiveId => IsShortcut ? TargetId ?? Id : Id;
    public bool IsFolder => EffectiveMime == FolderMime;
}

/// <summary>Google Drive-ı yalnız oxuyan müştəri (xidmət hesabı ilə).</summary>
public interface IDriveClient
{
    bool IsConfigured { get; }

    /// <summary>Açar qoyulub, amma oxunmayıbsa səbəbi (admin üçün). Açarın özü burada yazılmır.</summary>
    string? ConfigProblem { get; }

    /// <summary>Qovluğu kimlə paylaşmaq lazımdır (xidmət hesabının e-poçtu).</summary>
    string? ServiceAccountEmail { get; }

    /// <summary>Fayl tapılmırsa və ya xidmət hesabına paylaşılmayıbsa null.</summary>
    Task<DriveItem?> GetAsync(string id, CancellationToken ct);

    Task<IReadOnlyList<DriveItem>> ListChildrenAsync(string folderId, CancellationToken ct);

    Task<byte[]> DownloadAsync(string id, CancellationToken ct);

    /// <summary>Google Sənəd/Cədvəl/Təqdimatı başqa formata çevirib endirir.</summary>
    Task<byte[]> ExportAsync(string id, string mimeType, CancellationToken ct);
}

/// <summary>Sənədə qoyulan iz: kimə verildiyini göstərir.</summary>
public sealed record TraceMark(string Code, Guid UserId)
{
    public string Payload => $"MIMEDU|{Code}|{UserId:N}";
}

/// <summary>Sənəddə tapılan iz. UserId yalnız faylın xassələri silinməyibsə tapılır.</summary>
public sealed record FoundTrace(string Code, Guid? UserId, string Where);

/// <summary>PDF və Office sənədlərinə gizli iz qoyur və izi geri oxuyur.</summary>
public interface IDocumentMarker
{
    byte[] MarkPdf(byte[] pdf, TraceMark mark);

    /// <summary>docx, xlsx, pptx. Word-də mətnin içinə də görünməz iz yazılır.</summary>
    byte[] MarkOffice(byte[] content, string extension, TraceMark mark);

    /// <summary>Fayldakı izləri tapır (PDF, docx, xlsx, pptx və ya düz mətn).</summary>
    IReadOnlyList<FoundTrace> Read(byte[] content, string fileName);

    /// <summary>Yapışdırılmış mətndə (görünməz simvollar və ya kodun özü) izi tapır.</summary>
    IReadOnlyList<FoundTrace> ReadText(string text);
}
