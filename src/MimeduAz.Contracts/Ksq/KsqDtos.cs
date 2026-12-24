namespace MimeduAz.Contracts.Ksq;

/// <summary>Müəllimin saxlanmış KSQ testi (açar A/B + ballar).</summary>
public sealed record KsqTestDto(
    Guid Id,
    string Name,
    IReadOnlyList<int> ClosedPoints,
    IReadOnlyList<int> OpenPoints,
    IReadOnlyList<string?> KeyA,
    IReadOnlyList<string?> KeyB,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyList<string> ClosedStandards,
    IReadOnlyList<string> OpenStandards,
    IReadOnlyList<KsqOpenQuestionDto> OpenQuestions,
    string Fenn,
    string KsqNo);

/// <summary>Açıq sualın mətni, meyarı və müəllimin həlli.</summary>
public sealed class KsqOpenQuestionDto
{
    public string Sual { get; set; } = string.Empty;
    public string Meyar { get; set; } = string.Empty;
    public string Cavab { get; set; } = string.Empty;
}

/// <summary>Test yaratmaq və yeniləmək üçün eyni gövdə.</summary>
public sealed class SaveKsqTestRequest
{
    public string Name { get; set; } = string.Empty;
    public List<int> ClosedPoints { get; set; } = new();
    public List<int> OpenPoints { get; set; } = new();
    public List<string?> KeyA { get; set; } = new();
    public List<string?> KeyB { get; set; } = new();

    // Aşağıdakılar istəyə bağlıdır: göndərilməsə (null) mövcud dəyər dəyişmir —
    // bu sahələri bilməyən köhnə mobil versiya testi yeniləyəndə məlumat itmir.
    public List<string?>? ClosedStandards { get; set; }
    public List<string?>? OpenStandards { get; set; }
    public List<KsqOpenQuestionDto>? OpenQuestions { get; set; }
    public string? Fenn { get; set; }
    public string? KsqNo { get; set; }
}

/// <summary>
/// Yoxlanmış kartın nəticəsi. Sahə adları KSQ alətinin orijinal qeyd formatı ilə eynidir:
/// <c>id, test, testId, sinif, ad, variant, kod, cavablar, aciq, bal, max, sehv, ts</c>.
/// Hazır nəticədə (müəllim yalnız səhv nömrələri yazıb) <c>cavablar</c> boş siyahıdır, düz/səhv <c>sehv</c>-dəndir.
/// </summary>
public sealed record KsqResultDto(
    Guid Id,
    string Test,
    Guid TestId,
    string Sinif,
    string Ad,
    string Variant,
    string Kod,
    IReadOnlyList<string?> Cavablar,
    IReadOnlyList<decimal> Aciq,
    decimal Bal,
    decimal Max,
    IReadOnlyList<int> Sehv,
    DateTime Ts);

/// <summary>Nəticələr siyahısı + filtr üçün mövcud siniflər (sinif filtrindən asılı olmadan).</summary>
public sealed record KsqResultListDto(
    IReadOnlyList<KsqResultDto> Items,
    IReadOnlyList<string> Classes);

/// <summary>
/// Nəticəni saxlamaq üçün gövdə. Bal göndərilmir — server açara görə özü hesablayır.
/// </summary>
public sealed class SaveKsqResultRequest
{
    public Guid TestId { get; set; }
    public string? Sinif { get; set; }
    public string? Ad { get; set; }
    public string Variant { get; set; } = "A";
    public string? Kod { get; set; }
    public List<string?> Cavablar { get; set; } = new();
    public List<decimal?> Aciq { get; set; } = new();

    /// <summary>
    /// Hazır nəticə: vərəqi müəllim özü yoxlayıb, hərfləri yox, yalnız səhv qapalı sualların nömrələrini yazır.
    /// Boş siyahı — səhvi yoxdur; null — adi nəticə (<see cref="Cavablar"/> açarla tutuşdurulur).
    /// Göndəriləndə açar tələb olunmur və <see cref="Cavablar"/> boş olmalıdır.
    /// </summary>
    public List<int>? Sehv { get; set; }
}

/// <summary>"Hamısını saxla" düyməsi üçün.</summary>
public sealed class SaveKsqResultsBulkRequest
{
    public List<SaveKsqResultRequest> Items { get; set; } = new();
}

/// <summary>
/// AI-ın şəkildən oxuduğu kart. Şəkil özü heç yerdə saxlanmır.
/// <c>aciqCavablar</c> — açıq suallara yazılmış mətn (müəllimə ipucu), bal deyil.
/// </summary>
public sealed record KsqScanResultDto(
    string? Ad,
    string? Variant,
    string? Kod,
    IReadOnlyList<string?> Cavablar,
    IReadOnlyList<string?> AciqCavablar,
    IReadOnlyList<int> Unsure,
    string? Qeyd,
    IReadOnlyList<int>? Bos = null,
    IReadOnlyList<decimal?>? AciqBal = null,
    string? Eminlik = null);

/// <summary>Sinif yazılmamış nəticələri bir sinfə aid etmək.</summary>
public sealed class AssignKsqClassRequest
{
    public Guid TestId { get; set; }
    public string Sinif { get; set; } = string.Empty;
}

public sealed record AssignKsqClassResultDto(int Updated);

/// <summary>Təhlil sənədi üçün müəllimin məlumatları.</summary>
public sealed record KsqProfileDto(
    string School,
    string Teacher,
    IReadOnlyList<KsqClassSizeDto> ClassSizes);

public sealed class KsqClassSizeDto
{
    public string Sinif { get; set; } = string.Empty;
    public int Count { get; set; }
}

public sealed class SaveKsqProfileRequest
{
    public string? School { get; set; }
    public string? Teacher { get; set; }
    public List<KsqClassSizeDto> ClassSizes { get; set; } = new();
}
