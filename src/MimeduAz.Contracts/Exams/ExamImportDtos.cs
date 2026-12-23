using MimeduAz.Domain.Enums;

namespace MimeduAz.Contracts.Exams;

/// <summary>Hazır testdən oxunan bir sual. Müəllim yoxlayana qədər heç yerdə saxlanmır.</summary>
public sealed record ExamImportQuestionDto(
    string QuestionText,
    IReadOnlyList<string> Options,
    /// <summary>Sənəddə açar və ya işarə varsa düzgün variant; yoxdursa null — müəllim özü seçir.</summary>
    int? CorrectOptionIndex,
    /// <summary>Sual şəkil, qrafik və ya sxem olmadan anlaşılmır.</summary>
    bool HasPicture,
    /// <summary>Word faylındakı şəklin nömrəsi (<c>[ŞƏKİL 3]</c> → 3), varsa.</summary>
    int? PictureNo,
    ExamQuestionKind Kind = ExamQuestionKind.Closed,
    /// <summary>Açıq sualın sənəddəki cavabı; yoxdursa null.</summary>
    string? CorrectAnswer = null,
    bool OrderMatters = false,
    /// <summary>Word faylındakı cədvəlin nömrəsi (<c>[CƏDVƏL 2]</c> → 2), varsa. Sayt onu şəklə çevirir.</summary>
    int? TableNo = null,
    /// <summary>Cədvəlin, qrafikin və ya şəklin səhifədəki yeri — sayt oradan kəsir.</summary>
    ExamImportAreaDto? Area = null,
    /// <summary>Yazılı sualın sənəddəki balı; yoxdursa null.</summary>
    int? Points = null,
    /// <summary>Bir neçə suala aid ortaq mətn.</summary>
    string? Passage = null);

/// <summary>Səhifə şəklindəki sahə: 0–1000 arası nisbi koordinatlar.</summary>
public sealed record ExamImportAreaDto(int Page, int X0, int Y0, int X1, int Y1);

public sealed record ExamImportDto(
    IReadOnlyList<ExamImportQuestionDto> Questions,
    /// <summary>Yazılı həll tələb edən sualların sayı — sınağa düşmür.</summary>
    int SkippedOpen,
    /// <summary>AI-ın qeydi (kəsilmiş səhifə, oxunmayan sual və s.), yoxdursa boş.</summary>
    string Note);
