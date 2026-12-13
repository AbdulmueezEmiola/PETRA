using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Petra.Infrastructure.Persistence.Entities;

namespace Petra.Infrastructure.Persistence.Configurations;

public sealed class ApprovalRequestConfiguration : IEntityTypeConfiguration<ApprovalRequestEntity>
{
    public void Configure(EntityTypeBuilder<ApprovalRequestEntity> b)
    {
        b.ToTable("ApprovalRequests");
        b.HasKey(x => x.ApprovalRequestId);

        b.Property(x => x.RequestedBy).HasMaxLength(100).IsRequired();
        b.Property(x => x.Status).HasMaxLength(16).IsRequired();
        b.Property(x => x.DecidedBy).HasMaxLength(100);
        b.Property(x => x.Reason).HasMaxLength(1024);
        b.Property(x => x.IdempotencyKey).HasMaxLength(100);
        b.Property(x => x.RequestedAt).IsRequired();
        b.Property(x => x.RowVersion).IsRowVersion().IsConcurrencyToken();

        // One approval request per exception, for the lifetime of the exception.
        b.HasIndex(x => x.ExceptionId).IsUnique()
            .HasDatabaseName("UX_ApprovalRequests_Exception");

        b.HasIndex(x => x.IdempotencyKey).IsUnique()
            .HasFilter("[IdempotencyKey] IS NOT NULL")
            .HasDatabaseName("UX_ApprovalRequests_IdempotencyKey");
    }
}
