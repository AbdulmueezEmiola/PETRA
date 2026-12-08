using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Petra.Infrastructure.Persistence.Entities;

namespace Petra.Infrastructure.Persistence.Configurations;

public sealed class ExceptionConfiguration : IEntityTypeConfiguration<ExceptionEntity>
{
    public void Configure(EntityTypeBuilder<ExceptionEntity> b)
    {
        b.ToTable("Exceptions");
        b.HasKey(x => x.ExceptionId);

        b.Property(x => x.RuleCode).HasMaxLength(32).IsRequired();
        b.Property(x => x.Severity).HasMaxLength(16).IsRequired();
        b.Property(x => x.Status).HasMaxLength(32).IsRequired();
        b.Property(x => x.Message).HasMaxLength(1024).IsRequired();
        b.Property(x => x.RaisedAt).IsRequired();
        b.Property(x => x.RowVersion).IsRowVersion().IsConcurrencyToken();

        b.HasIndex(x => new { x.PaymentId, x.RuleCode })
            .IsUnique()
            .HasDatabaseName("UX_Exceptions_Payment_Rule");

        b.HasIndex(x => x.Status);
    }
}