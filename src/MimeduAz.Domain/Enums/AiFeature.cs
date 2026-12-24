namespace MimeduAz.Domain.Enums;

/// <summary>AI-a sorğu göndərən funksiyalar (limit və xərc hesabı bu bölgü ilə aparılır).</summary>
public enum AiFeature
{
    /// <summary>Cavab kartının şəkildən oxunması (qapalı suallar).</summary>
    Card = 1,

    /// <summary>Açıq sualın meyara görə AI ilə yoxlanması.</summary>
    OpenGrade = 2,

    /// <summary>Sual vərəqindən açar çıxarmaq (AI sualları həll edir).</summary>
    Solve = 3,

    /// <summary>Açarı Word faylından / şəkildən oxumaq.</summary>
    KeyExtract = 4,

    /// <summary>Açıq sualın meyarını şəkildən oxumaq.</summary>
    Criteria = 5,

    /// <summary>Standartları KSQ vərəqindən oxumaq.</summary>
    Standards = 6,

    /// <summary>Təlim proqramını ad/təsvir/posterə görə yaratmaq (yalnız admin).</summary>
    Syllabus = 7,

    /// <summary>Hazır testdən (Word, PDF, şəkil) sınaq suallarını oxumaq.</summary>
    ExamImport = 8,

    /// <summary>Müəllimin özü yoxladığı sinif siyahısını (hazır nəticələri) şəkildən oxumaq.</summary>
    ClassResults = 9
}
