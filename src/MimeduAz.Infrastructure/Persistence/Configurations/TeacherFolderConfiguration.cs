using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MimeduAz.Domain.Entities;

namespace MimeduAz.Infrastructure.Persistence.Configurations;

public sealed class TeacherFolderConfiguration : IEntityTypeConfiguration<TeacherFolder>
{
    public void Configure(EntityTypeBuilder<TeacherFolder> builder)
    {
        builder.ToTable("teacher_folders");
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Name).IsRequired().HasMaxLength(200);
        builder.Property(f => f.Subject).IsRequired().HasMaxLength(100);
        builder.Property(f => f.Description).IsRequired().HasMaxLength(3000);
        builder.Property(f => f.Contents).IsRequired().HasMaxLength(4000);
        builder.Property(f => f.Price).HasPrecision(10, 2);
        builder.Property(f => f.DriveUrl).HasMaxLength(1000);
        builder.Property(f => f.GroupUrl).HasMaxLength(1000);
        builder.Property(f => f.ContactPhone).HasMaxLength(20);
        builder.Property(f => f.PosterPath).HasMaxLength(500);
        builder.Property(f => f.GuideVideoUrl).HasMaxLength(1000);
    }
}

public sealed class FolderMembershipConfiguration : IEntityTypeConfiguration<FolderMembership>
{
    public void Configure(EntityTypeBuilder<FolderMembership> builder)
    {
        builder.ToTable("folder_memberships");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.DriveEmail).HasMaxLength(256);

        builder.HasOne(m => m.Folder)
            .WithMany(f => f.Memberships)
            .HasForeignKey(m => m.FolderId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(m => m.User)
            .WithMany()
            .HasForeignKey(m => m.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(m => new { m.FolderId, m.UserId }).IsUnique();
        builder.HasIndex(m => m.ExpiresAt);
    }
}
