namespace MimeduAz.Contracts.Exams;

/// <summary>Müəllim adi sınaqları sata bilirmi. İcazəni hər müəllimə admin ayrıca verir.</summary>
public sealed record ExamSalePermissionDto(bool Allowed, DateTime? RequestedAt);

public sealed class SetExamSalesRequest
{
    public bool Allowed { get; set; }
}

public sealed class ReportExamRequest
{
    public string Text { get; set; } = string.Empty;
}

public sealed record ExamReportDto(
    Guid Id,
    Guid ExamId,
    string ExamName,
    string AuthorName,
    string ReporterName,
    string ReporterEmail,
    string Text,
    DateTime CreatedAt);

/// <summary>Moderator üçün: sınağın sualları başqa müəllimlərin sınaqları ilə nə qədər üst-üstə düşür.</summary>
public sealed record ExamOriginDto(
    int QuestionCount,
    IReadOnlyList<SimilarExamDto> Similar,
    /// <summary>Bu sınağa indiyədək gələn şikayətlərin sayı.</summary>
    int ReportCount,
    ExamSalePermissionDto Sales);

public sealed record SimilarExamDto(
    Guid ExamId,
    string Name,
    string AuthorName,
    DateTime CreatedAt,
    bool IsPrivate,
    /// <summary>Yoxlanan sınaqdakı oxşar sualların nömrələri (1-dən).</summary>
    IReadOnlyList<int> Questions);
