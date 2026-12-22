using MimeduAz.Domain.Enums;

namespace MimeduAz.Domain.Entities;

/// <summary>Müəllimin təlimə yazılması.</summary>
public class Enrollment
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }
    public ApplicationUser? User { get; set; }

    public Guid TrainingId { get; set; }
    public Training? Training { get; set; }

    public int ProgressPercent { get; set; }
    public EnrollmentStatus Status { get; set; } = EnrollmentStatus.InProgress;
    public DateTime EnrolledAt { get; set; } = DateTime.UtcNow;

    /// <summary>Təlim 100% tamamlandığı an.</summary>
    public DateTime? CompletedAt { get; set; }

    /// <summary>Drive-dakı videolara baxacağı Gmail (saytdakı e-poçtdan fərqli ola bilər).</summary>
    public string? DriveEmail { get; set; }

    /// <summary>Gmail-in yazıldığı/dəyişdirildiyi an — gözləyənləri xatırlatmaq üçün.</summary>
    public DateTime? DriveRequestedAt { get; set; }

    /// <summary>Admin videonu Drive-da bu Gmail ilə paylaşıb. null — Drive linkləri hələ gizlidir.</summary>
    public DateTime? DriveGrantedAt { get; set; }

    public ICollection<LessonCompletion> CompletedLessons { get; set; } = new List<LessonCompletion>();
}
