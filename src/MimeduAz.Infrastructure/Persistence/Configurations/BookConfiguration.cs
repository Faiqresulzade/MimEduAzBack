using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MimeduAz.Domain.Entities;

namespace MimeduAz.Infrastructure.Persistence.Configurations;

public sealed class BookConfiguration : IEntityTypeConfiguration<Book>
{
    public void Configure(EntityTypeBuilder<Book> builder)
    {
        builder.ToTable("books");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Title).IsRequired().HasMaxLength(180);
        builder.Property(b => b.Subject).IsRequired().HasMaxLength(100);
        builder.Property(b => b.Description).IsRequired().HasMaxLength(3000);
        builder.Property(b => b.Contents).IsRequired().HasMaxLength(4000);
        builder.Property(b => b.Price).HasPrecision(10, 2);
        builder.Property(b => b.DeliveryFee).HasPrecision(10, 2);
        builder.Property(b => b.ExtraDeliveryFee).HasPrecision(10, 2);
        builder.Property(b => b.CoverPath).HasMaxLength(500);
    }
}
