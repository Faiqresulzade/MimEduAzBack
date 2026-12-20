using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MimeduAz.Domain.Entities;

namespace MimeduAz.Infrastructure.Persistence.Configurations;

public sealed class TeacherVerificationConfiguration : IEntityTypeConfiguration<TeacherVerification>
{
    public void Configure(EntityTypeBuilder<TeacherVerification> builder)
    {
        builder.ToTable("teacher_verifications");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.FullName).IsRequired().HasMaxLength(150);
        builder.Property(v => v.Subject).IsRequired().HasMaxLength(100);
        builder.Property(v => v.ExtraSubjects).HasMaxLength(500);
        builder.Property(v => v.School).HasMaxLength(200);
        builder.Property(v => v.Note).HasMaxLength(300);
        builder.Property(v => v.DocumentType).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(v => v.FilePath).HasMaxLength(500);
        builder.Property(v => v.Status).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(v => v.RejectionReason).HasMaxLength(500);

        builder.HasOne(v => v.User)
            .WithMany()
            .HasForeignKey(v => v.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(v => v.UserId).IsUnique();
        builder.HasIndex(v => v.Status);
    }
}
