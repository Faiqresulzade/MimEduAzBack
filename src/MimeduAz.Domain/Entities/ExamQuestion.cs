using MimeduAz.Domain.Enums;

namespace MimeduAz.Domain.Entities;

/// <summary>
/// Sınaq sualı. Mətn və şəkil bir-birini əvəz etmir, tamamlayır:
/// sadə sual yalnız mətn, düsturlu/qrafikli sual isə şəkil (və opsional izah mətni) ola bilər.
/// </summary>
public class ExamQuestion
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid SectionId { get; set; }
    public ExamSection? Section { get; set; }

    public int OrderIndex { get; set; }

    /// <summary>
    /// Sualın mətni. LaTeX ifadələri ($...$) saxlanıla bilər - render frontend tərəfdədir.
    /// Sual tamamilə şəkildən ibarətdirsə boş qala bilər.
    /// </summary>
    public string QuestionText { get; set; } = string.Empty;

    /// <summary>
    /// Bir neçə suala aid ortaq mətn (oxu mətni, situasiya). Ardıcıl suallarda eynidirsə, ekranda bir dəfə göstərilir.
    /// </summary>
    public string? Passage { get; set; }

    /// <summary>
    /// Sual şəklinin fayl saxlayıcısındakı nisbi yolu. Düstur, qrafik və cədvəl olan
    /// suallar üçün - müəllim şəkli yükləyir, variantlar A/B/C/D kimi qalır.
    /// </summary>
    public string? ImagePath { get; set; }

    /// <summary>Cavab variantları. LaTeX ifadəsi saxlaya bilər.</summary>
    public List<string> Options { get; set; } = new();

    /// <summary>Düzgün variantın <see cref="Options"/> içindəki indeksi. Sınaq gedərkən API cavabında HEÇ VAXT göndərilmir.</summary>
    public int CorrectOptionIndex { get; set; }

    public ExamQuestionKind Kind { get; set; } = ExamQuestionKind.Closed;

    /// <summary>Açıq sualın düzgün cavabı: 12,5 · 1,2,4 · 1-a,c; 2-b. Yazılı sualda nümunə cavab və ya meyar (boş ola bilər). Sınaq gedərkən HEÇ VAXT göndərilmir.</summary>
    public string? CorrectAnswer { get; set; }

    /// <summary>Sualın (yazılı sualda ən yüksək) balı. Müəllim bal təyin etməyibsə 1.</summary>
    public int Points { get; set; } = 1;

    /// <summary>Müəllimin yazdığı nümunə («belə yazın»). null — tipin hazır nümunəsi göstərilir.</summary>
    public string? AnswerHint { get; set; }

    /// <summary>Seçim sualında ardıcıllıq vacibdir (2,1,3 ≠ 1,2,3).</summary>
    public bool OrderMatters { get; set; }

    public ICollection<ExamAnswer> Answers { get; set; } = new List<ExamAnswer>();
}
