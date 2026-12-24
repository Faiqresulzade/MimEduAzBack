using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MimeduAz.Domain.Entities;
using MimeduAz.Domain.Enums;

namespace MimeduAz.Infrastructure.Persistence.Configurations;

public sealed class ExamConfiguration : IEntityTypeConfiguration<Exam>
{
    public void Configure(EntityTypeBuilder<Exam> builder)
    {
        builder.ToTable("exams");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Name).IsRequired().HasMaxLength(200);
        builder.Property(e => e.Description).IsRequired().HasMaxLength(2000);
        builder.Property(e => e.Subject).IsRequired().HasMaxLength(100);
        builder.Property(e => e.Price).HasPrecision(10, 2);
        builder.Property(e => e.PassPercent).HasDefaultValue(60);
        builder.Property(e => e.Status).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.RejectionReason).HasMaxLength(500);

        builder.HasOne(e => e.Author)
            .WithMany()
            .HasForeignKey(e => e.AuthorId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(e => e.Sections)
            .WithOne(s => s.Exam)
            .HasForeignKey(s => s.ExamId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(e => e.Attempts)
            .WithOne(a => a.Exam)
            .HasForeignKey(a => a.ExamId)
            .OnDelete(DeleteBehavior.Cascade);

        // Bir təlimin bir imtahanı. Qeydiyyatı olan təlim onsuz da silinmir, ona görə kaskad nəticə itirmir.
        builder.HasOne(e => e.Training)
            .WithMany()
            .HasForeignKey(e => e.TrainingId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(e => e.TrainingId).IsUnique();

        builder.HasIndex(e => new { e.Status, e.Subject });
    }
}

public sealed class ExamSectionConfiguration : IEntityTypeConfiguration<ExamSection>
{
    public void Configure(EntityTypeBuilder<ExamSection> builder)
    {
        builder.ToTable("exam_sections");
        builder.HasKey(s => s.Id);

        builder.Property(s => s.Subject).IsRequired().HasMaxLength(100);

        builder.HasMany(s => s.Questions)
            .WithOne(q => q.Section)
            .HasForeignKey(q => q.SectionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(s => new { s.ExamId, s.OrderIndex });
    }
}

public sealed class ExamQuestionConfiguration : IEntityTypeConfiguration<ExamQuestion>
{
    public void Configure(EntityTypeBuilder<ExamQuestion> builder)
    {
        builder.ToTable("exam_questions");
        builder.HasKey(q => q.Id);

        // Şəkildən ibarət sualda mətn boş qala bilər, ona görə IsRequired yoxdur.
        // LaTeX ifadələri uzun ola bildiyi üçün limit quiz suallarından genişdir.
        builder.Property(q => q.QuestionText).HasMaxLength(2000);
        builder.Property(q => q.ImagePath).HasMaxLength(400);
        builder.Property(q => q.Passage).HasMaxLength(8000);

        // Variantlar Postgres-in doğma text[] massivində saxlanılır.
        builder.Property(q => q.Options).HasColumnType("text[]");

        builder.Property(q => q.Kind).IsRequired().HasConversion<string>().HasMaxLength(20)
            .HasDefaultValue(ExamQuestionKind.Closed).HasSentinel(ExamQuestionKind.Closed);
        builder.Property(q => q.CorrectAnswer).HasMaxLength(2000);
        builder.Property(q => q.Points).HasDefaultValue(1).HasSentinel(1);
        builder.Property(q => q.AnswerHint).HasMaxLength(100);

        builder.HasMany(q => q.Answers)
            .WithOne(a => a.Question)
            .HasForeignKey(a => a.QuestionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(q => new { q.SectionId, q.OrderIndex });
    }
}

public sealed class ExamAttemptConfiguration : IEntityTypeConfiguration<ExamAttempt>
{
    public void Configure(EntityTypeBuilder<ExamAttempt> builder)
    {
        builder.ToTable("exam_attempts");
        builder.HasKey(a => a.Id);

        builder.Property(a => a.Status).IsRequired().HasConversion<string>().HasMaxLength(20);

        builder.HasOne(a => a.User)
            .WithMany()
            .HasForeignKey(a => a.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(a => a.Answers)
            .WithOne(x => x.Attempt)
            .HasForeignKey(x => x.AttemptId)
            .OnDelete(DeleteBehavior.Cascade);

        // Bir istifadəçi bir sınağı bir dəfə verir - təkrar cəhd bu indekslə də qorunur.
        builder.HasIndex(a => new { a.UserId, a.ExamId }).IsUnique();
    }
}

public sealed class ExamAnswerConfiguration : IEntityTypeConfiguration<ExamAnswer>
{
    public void Configure(EntityTypeBuilder<ExamAnswer> builder)
    {
        builder.ToTable("exam_answers");
        builder.HasKey(a => a.Id);

        builder.Property(a => a.AnswerText).HasMaxLength(4000);
        builder.Property(a => a.Points).HasPrecision(6, 2);

        // Eyni sual bir cəhddə yalnız bir dəfə cavablandırıla bilər.
        builder.HasIndex(a => new { a.AttemptId, a.QuestionId }).IsUnique();
    }
}

public sealed class ExamAnswerPhotoConfiguration : IEntityTypeConfiguration<ExamAnswerPhoto>
{
    public void Configure(EntityTypeBuilder<ExamAnswerPhoto> builder)
    {
        builder.ToTable("exam_answer_photos");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Path).IsRequired().HasMaxLength(400);

        builder.HasOne(p => p.Attempt)
            .WithMany(a => a.Photos)
            .HasForeignKey(p => p.AttemptId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(p => p.ClassAttempt)
            .WithMany(a => a.Photos)
            .HasForeignKey(p => p.ClassAttemptId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(p => p.Question)
            .WithMany()
            .HasForeignKey(p => p.QuestionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ExamClassConfiguration : IEntityTypeConfiguration<ExamClass>
{
    public void Configure(EntityTypeBuilder<ExamClass> builder)
    {
        builder.ToTable("exam_classes");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Name).IsRequired().HasMaxLength(60);
        builder.Property(c => c.Code).IsRequired().HasMaxLength(12);
        builder.HasIndex(c => c.Code).IsUnique();

        builder.HasOne(c => c.Exam)
            .WithMany()
            .HasForeignKey(c => c.ExamId)
            .OnDelete(DeleteBehavior.Cascade);

        // Sinif sahibi ilə birlikdə silinir, sınağın müəllifinə keçmir.
        builder.HasOne(c => c.Owner)
            .WithMany()
            .HasForeignKey(c => c.OwnerId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(c => c.Attempts)
            .WithOne(a => a.Class)
            .HasForeignKey(a => a.ClassId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ExamClassAttemptConfiguration : IEntityTypeConfiguration<ExamClassAttempt>
{
    public void Configure(EntityTypeBuilder<ExamClassAttempt> builder)
    {
        builder.ToTable("exam_class_attempts");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.StudentName).IsRequired().HasMaxLength(60);
        builder.Property(a => a.NameKey).IsRequired().HasMaxLength(60);
        builder.Property(a => a.Status).IsConcurrencyToken().IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Answers).HasColumnType("integer[]");
        builder.Property(a => a.TextAnswers).HasColumnType("text[]");
        builder.Property(a => a.GivenPoints).HasColumnType("numeric[]");
        builder.HasIndex(a => a.Token).IsUnique();
        builder.HasIndex(a => new { a.ClassId, a.NameKey }).IsUnique();
    }
}

public sealed class ExamReportConfiguration : IEntityTypeConfiguration<ExamReport>
{
    public void Configure(EntityTypeBuilder<ExamReport> builder)
    {
        builder.ToTable("exam_reports");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Text).IsRequired().HasMaxLength(1000);

        builder.HasOne(r => r.Exam).WithMany().HasForeignKey(r => r.ExamId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(r => r.User).WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(r => r.ResolvedAt);
    }
}
