using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MimeduAz.Domain.Entities;

namespace MimeduAz.Infrastructure.Persistence.Configurations;

public sealed class CabinetGroupConfiguration : IEntityTypeConfiguration<CabinetGroup>
{
    public void Configure(EntityTypeBuilder<CabinetGroup> builder)
    {
        builder.ToTable("cabinet_groups");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Name).IsRequired().HasMaxLength(200);
        builder.Property(g => g.MeetUrl).HasMaxLength(500);
    }
}

public sealed class CabinetLessonConfiguration : IEntityTypeConfiguration<CabinetLesson>
{
    public void Configure(EntityTypeBuilder<CabinetLesson> builder)
    {
        builder.ToTable("cabinet_lessons");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Subject).IsRequired().HasMaxLength(100);
        builder.Property(l => l.Title).IsRequired().HasMaxLength(200);
        builder.Property(l => l.VideoUrl).HasMaxLength(1000);
        builder.Property(l => l.ExamFileId).HasMaxLength(200);

        builder.HasOne(l => l.Group).WithMany(g => g.Lessons)
            .HasForeignKey(l => l.GroupId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(l => l.Exam).WithMany()
            .HasForeignKey(l => l.ExamId).OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(l => new { l.GroupId, l.OrderIndex });
        // Bir sınaq bir dərsindir: giriş və açılma vaxtı dərsdən oxunur.
        builder.HasIndex(l => l.ExamId).IsUnique();
    }
}

public sealed class CabinetMemberConfiguration : IEntityTypeConfiguration<CabinetMember>
{
    public void Configure(EntityTypeBuilder<CabinetMember> builder)
    {
        builder.ToTable("cabinet_members");
        builder.HasKey(m => m.Id);
        builder.HasOne(m => m.Group).WithMany(g => g.Members)
            .HasForeignKey(m => m.GroupId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(m => m.User).WithMany()
            .HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(m => new { m.UserId, m.GroupId }).IsUnique();
    }
}
