namespace MimeduAz.Domain.Entities;

/// <summary>
/// Yazılı cavabın şəkli (dəftərdən). Fayl "private/" altındadır: yalnız cavabı yazan və yoxlayan müəllim görür.
/// Hesabla işləyəndə <see cref="AttemptId"/>, sinif kodu ilə işləyəndə <see cref="ClassAttemptId"/> doludur.
/// </summary>
public class ExamAnswerPhoto
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid? AttemptId { get; set; }
    public ExamAttempt? Attempt { get; set; }

    public Guid? ClassAttemptId { get; set; }
    public ExamClassAttempt? ClassAttempt { get; set; }

    public Guid QuestionId { get; set; }
    public ExamQuestion? Question { get; set; }

    public string Path { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
