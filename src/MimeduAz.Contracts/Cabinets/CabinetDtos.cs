using MimeduAz.Domain.Enums;

namespace MimeduAz.Contracts.Cabinets;

public sealed record CabinetSummaryDto(Guid Id, string Name, bool IsOpen, int LessonCount, int MemberCount);

public sealed record CabinetDto(
    Guid Id,
    string Name,
    bool IsOpen,
    /// <summary>Görüş linki. Müəllimə yalnız dərsə az qalmış gəlir, adminə həmişə.</summary>
    string? MeetUrl,
    IReadOnlyList<CabinetLessonDto> Lessons);

public sealed record CabinetLessonDto(
    Guid Id,
    int OrderIndex,
    string Subject,
    string Title,
    DateTime? StartsAt,
    int DurationMinutes,
    string? VideoUrl,
    /// <summary>İndi qoşulmaq olar (dərsə 1 saat qalandan bitənədək).</summary>
    bool IsLive,
    bool IsPast,
    CabinetExamDto? Exam);

/// <summary>Dərsin sınağı — cari istifadəçinin vəziyyəti ilə.</summary>
public sealed record CabinetExamDto(
    Guid ExamId,
    int QuestionCount,
    int DurationMinutes,
    /// <summary>Sınağın açıldığı an. null — dərsin vaxtı yazılmayıb.</summary>
    DateTime? OpensAt,
    bool IsOpen,
    Guid? AttemptId,
    ExamAttemptStatus? Status,
    int? ScorePercent,
    int PendingCount);

public sealed record CabinetMemberDto(
    Guid Id,
    Guid UserId,
    string FullName,
    string? Email,
    string? Phone,
    IReadOnlyList<CabinetScoreDto> Scores);

public sealed record CabinetScoreDto(
    Guid LessonId, Guid AttemptId, ExamAttemptStatus Status, int ScorePercent, int PendingCount);

public sealed class SaveCabinetRequest
{
    public string Name { get; set; } = string.Empty;
    public bool IsOpen { get; set; }
    public string? MeetUrl { get; set; }
}

public sealed class SaveCabinetLessonsRequest
{
    public List<SaveCabinetLessonRequest> Lessons { get; set; } = new();
}

public sealed class SaveCabinetLessonRequest
{
    /// <summary>Mövcud dərsin id-si; yeni dərsdə null.</summary>
    public Guid? Id { get; set; }
    public string Subject { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public DateTime? StartsAt { get; set; }
    public int DurationMinutes { get; set; } = 90;
    public string? VideoUrl { get; set; }
}

/// <summary>Drive qovluğundan sınaqların dərslərə bağlanmasının nəticəsi.</summary>
public sealed record CabinetImportDto(
    int Attached,
    /// <summary>Adı heç bir dərsin mövzusuna uyğun gəlməyən fayllar.</summary>
    IReadOnlyList<string> Unmatched,
    IReadOnlyList<string> Problems);

public sealed class AddCabinetMemberRequest
{
    public string Email { get; set; } = string.Empty;
}
