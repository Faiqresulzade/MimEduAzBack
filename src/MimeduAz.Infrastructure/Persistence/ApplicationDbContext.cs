using System.Reflection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using MimeduAz.Application.Common.Interfaces;
using MimeduAz.Domain.Entities;

namespace MimeduAz.Infrastructure.Persistence;

public sealed class ApplicationDbContext
    : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>, IApplicationDbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) { }

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Resource> Resources => Set<Resource>();
    public DbSet<Training> Trainings => Set<Training>();
    public DbSet<TrainingSyllabusItem> TrainingSyllabusItems => Set<TrainingSyllabusItem>();
    public DbSet<TrainingLesson> TrainingLessons => Set<TrainingLesson>();
    public DbSet<LessonCompletion> LessonCompletions => Set<LessonCompletion>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();
    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<Quiz> Quizzes => Set<Quiz>();
    public DbSet<QuizQuestion> QuizQuestions => Set<QuizQuestion>();
    public DbSet<QuizAttempt> QuizAttempts => Set<QuizAttempt>();
    public DbSet<Exam> Exams => Set<Exam>();
    public DbSet<ExamSection> ExamSections => Set<ExamSection>();
    public DbSet<ExamQuestion> ExamQuestions => Set<ExamQuestion>();
    public DbSet<ExamAttempt> ExamAttempts => Set<ExamAttempt>();
    public DbSet<ExamClass> ExamClasses => Set<ExamClass>();
    public DbSet<ExamClassAttempt> ExamClassAttempts => Set<ExamClassAttempt>();
    public DbSet<ExamAnswer> ExamAnswers => Set<ExamAnswer>();
    public DbSet<ExamAnswerPhoto> ExamAnswerPhotos => Set<ExamAnswerPhoto>();
    public DbSet<Certificate> Certificates => Set<Certificate>();
    public DbSet<BlogPost> BlogPosts => Set<BlogPost>();
    public DbSet<RequestLog> RequestLogs => Set<RequestLog>();
    public DbSet<KsqTest> KsqTests => Set<KsqTest>();
    public DbSet<KsqResult> KsqResults => Set<KsqResult>();
    public DbSet<KsqProfile> KsqProfiles => Set<KsqProfile>();
    public DbSet<AiUsageLog> AiUsageLogs => Set<AiUsageLog>();
    public DbSet<AiQuotaGrant> AiQuotaGrants => Set<AiQuotaGrant>();
    public DbSet<AiSettings> AiSettings => Set<AiSettings>();
    public DbSet<PaymentLog> PaymentLogs => Set<PaymentLog>();
    public DbSet<PayoutRequest> PayoutRequests => Set<PayoutRequest>();
    public DbSet<TeacherVerification> TeacherVerifications => Set<TeacherVerification>();
    public DbSet<UserNotification> UserNotifications => Set<UserNotification>();
    public DbSet<ExamReport> ExamReports => Set<ExamReport>();
    public DbSet<Book> Books => Set<Book>();
    public DbSet<CertificateSeal> CertificateSeals => Set<CertificateSeal>();
    public DbSet<TeacherFolder> TeacherFolders => Set<TeacherFolder>();
    public DbSet<FolderMembership> FolderMemberships => Set<FolderMembership>();
    public DbSet<CabinetGroup> CabinetGroups => Set<CabinetGroup>();
    public DbSet<CabinetLesson> CabinetLessons => Set<CabinetLesson>();
    public DbSet<CabinetMember> CabinetMembers => Set<CabinetMember>();

    // IApplicationDbContext, IdentityDbContext-in Users/Roles/UserRoles xassələrini yenidən elan etmir -
    // baza sinfindəki DbSet-lər interfeysi olduğu kimi qarşılayır.
    DbSet<IdentityUserRole<Guid>> IApplicationDbContext.UserRoles => UserRoles;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

        // Identity cədvəllərinə daha oxunaqlı adlar veririk.
        builder.Entity<ApplicationUser>().ToTable("users");
        builder.Entity<ApplicationRole>().ToTable("roles");
        builder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");
    }
}
