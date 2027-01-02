namespace MimeduAz.Contracts.Certificates;

public sealed record CertificateDto(
    Guid Id,
    string Code,
    string HolderName,
    string Description,
    Guid? TrainingId,
    string? TrainingName,
    DateTime IssuedAt);

/// <summary>Publik doğrulama cavabı.</summary>
public sealed record CertificateVerificationDto(
    bool IsValid,
    string Code,
    string? HolderName,
    string? Description,
    DateTime? IssuedAt);

public sealed class IssueCertificateRequest
{
    /// <summary>Sertifikat veriləcək istifadəçinin tam adı (mövcud istifadəçilər arasından tapılır).</summary>
    public string UserFullName { get; set; } = string.Empty;

    /// <summary>Verilsə istifadəçi e-poçta görə tapılır (eyni adlı hesablar qarışmasın). Ad onda yoxlanılmır.</summary>
    public string? UserEmail { get; set; }

    public Guid TrainingId { get; set; }
}

/// <summary>Admin siyahısı: kimə, nəyə görə, nə vaxt verilib.</summary>
public sealed record AdminCertificateDto(
    Guid Id,
    string Code,
    string HolderName,
    string? HolderEmail,
    /// <summary>"Training" | "Exam" | "Resource"</summary>
    string Kind,
    string Title,
    DateTime IssuedAt);

/// <summary>Möhür və imza yüklənibmi. Şəkillərin özü API ilə qaytarılmır.</summary>
public sealed record CertificateSealDto(bool HasStamp, bool HasSignature);

/// <summary>Təlim sertifikatının «nəyə görə» mətni. <c>Text</c> null-dursa <c>DefaultText</c> yazılır.</summary>
public sealed record TrainingCertificateTextDto(Guid TrainingId, string? Text, string DefaultText, bool HasExam);

public sealed class SaveTrainingCertificateTextRequest
{
    public string? Text { get; set; }
}
