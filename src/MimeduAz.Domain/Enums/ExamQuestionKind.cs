namespace MimeduAz.Domain.Enums;

/// <summary>Sınaq sualının tipi (DİM formatı). Yazılı cavabdan başqa hamısını sistem özü yoxlayır.</summary>
public enum ExamQuestionKind
{
    /// <summary>Qapalı: variantlardan biri.</summary>
    Closed = 0,

    /// <summary>Məsələ: cavabı bir ədəddir (12,5).</summary>
    Number = 1,

    /// <summary>Seçim: düzgün bəndlərin nömrələri (1,2,4).</summary>
    Choice = 2,

    /// <summary>Uyğunluq: 1-a,c; 2-b; 3-d.</summary>
    Match = 3,

    /// <summary>Yazılı cavab (izah, həll, situasiya): balı müəllim sonradan özü verir.</summary>
    Written = 4
}
