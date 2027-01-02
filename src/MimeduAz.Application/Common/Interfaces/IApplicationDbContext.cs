using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using MimeduAz.Domain.Entities;

namespace MimeduAz.Application.Common.Interfaces;

/// <summary>
/// Application qatının məlumat bazasına yeganə çıxışı.
/// Konkret <c>ApplicationDbContext</c> Infrastructure qatındadır — beləliklə
/// biznes məntiq EF Core provayderindən asılı qalmır və test edilə bilir.
/// </summary>
public interface IApplicationDbContext
{
    DbSet<ApplicationUser> Users { get; }
    DbSet<ApplicationRole> Roles { get; }
    DbSet<IdentityUserRole<Guid>> UserRoles { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<Resource> Resources { get; }
    DbSet<Training> Trainings { get; }
    DbSet<TrainingSyllabusItem> TrainingSyllabusItems { get; }
    DbSet<TrainingLesson> TrainingLessons { get; }
    DbSet<LessonCompletion> LessonCompletions { get; }
    DbSet<Enrollment> Enrollments { get; }
    DbSet<Cart> Carts { get; }
    DbSet<CartItem> CartItems { get; }
    DbSet<Order> Orders { get; }
    DbSet<OrderItem> OrderItems { get; }
    DbSet<Quiz> Quizzes { get; }
    DbSet<QuizQuestion> QuizQuestions { get; }
    DbSet<QuizAttempt> QuizAttempts { get; }
    DbSet<Exam> Exams { get; }
    DbSet<ExamSection> ExamSections { get; }
    DbSet<ExamQuestion> ExamQuestions { get; }
    DbSet<ExamAttempt> ExamAttempts { get; }
    DbSet<ExamAnswer> ExamAnswers { get; }
    DbSet<ExamAnswerPhoto> ExamAnswerPhotos { get; }
    DbSet<ExamReport> ExamReports { get; }
    DbSet<ExamClass> ExamClasses { get; }
    DbSet<ExamClassAttempt> ExamClassAttempts { get; }
    DbSet<Certificate> Certificates { get; }
    DbSet<CertificateSeal> CertificateSeals { get; }
    DbSet<BlogPost> BlogPosts { get; }
    DbSet<RequestLog> RequestLogs { get; }
    DbSet<KsqTest> KsqTests { get; }
    DbSet<KsqResult> KsqResults { get; }
    DbSet<KsqProfile> KsqProfiles { get; }
    DbSet<AiUsageLog> AiUsageLogs { get; }
    DbSet<AiQuotaGrant> AiQuotaGrants { get; }
    DbSet<AiSettings> AiSettings { get; }
    DbSet<PaymentLog> PaymentLogs { get; }
    DbSet<PayoutRequest> PayoutRequests { get; }
    DbSet<TeacherVerification> TeacherVerifications { get; }
    DbSet<UserNotification> UserNotifications { get; }
    DbSet<Book> Books { get; }
    DbSet<TeacherFolder> TeacherFolders { get; }
    DbSet<FolderMembership> FolderMemberships { get; }
    DbSet<CabinetGroup> CabinetGroups { get; }
    DbSet<CabinetLesson> CabinetLessons { get; }
    DbSet<CabinetMember> CabinetMembers { get; }

    DatabaseFacade Database { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
