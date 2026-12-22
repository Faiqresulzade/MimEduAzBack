using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MimeduAz.Domain.Entities;

namespace MimeduAz.Infrastructure.Persistence.Configurations;

public sealed class AiUsageLogConfiguration : IEntityTypeConfiguration<AiUsageLog>
{
    public void Configure(EntityTypeBuilder<AiUsageLog> builder)
    {
        builder.ToTable("ai_usage_logs");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Feature).HasConversion<int>();
        builder.Property(l => l.Model).IsRequired().HasMaxLength(200);
        builder.Property(l => l.CostUsd).HasPrecision(12, 6);

        // Limit yoxlaması: müəllim + funksiya + tarix; gündəlik ümumi limit: tarix.
        builder.HasIndex(l => new { l.UserId, l.Feature, l.CreatedAt });
        builder.HasIndex(l => l.CreatedAt);

        // İstifadəçi silinsə də xərc qeydi qalır.
        builder.HasOne(l => l.User).WithMany().HasForeignKey(l => l.UserId).OnDelete(DeleteBehavior.SetNull);
    }
}

public sealed class AiSettingsConfiguration : IEntityTypeConfiguration<AiSettings>
{
    public void Configure(EntityTypeBuilder<AiSettings> builder)
    {
        builder.ToTable("ai_settings");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.MonthlyBudgetUsd).HasPrecision(10, 2);
        builder.Property(s => s.BudgetWarnedMonth).IsConcurrencyToken();
        builder.Property(s => s.BudgetStoppedMonth).IsConcurrencyToken();
        builder.HasData(new AiSettings());
    }
}

public sealed class AiQuotaGrantConfiguration : IEntityTypeConfiguration<AiQuotaGrant>
{
    public void Configure(EntityTypeBuilder<AiQuotaGrant> builder)
    {
        builder.ToTable("ai_quota_grants");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Feature).HasConversion<int>();
        builder.Property(g => g.Note).IsRequired().HasMaxLength(500);
        builder.HasIndex(g => new { g.UserId, g.Feature });
        builder.HasOne(g => g.User).WithMany().HasForeignKey(g => g.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
