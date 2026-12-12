using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Petra.Infrastructure.Persistence.Entities;

namespace Petra.Infrastructure.Persistence.Configurations;

public sealed class PaymentFileConfiguration : IEntityTypeConfiguration<PaymentFileEntity>
{
    public void Configure(EntityTypeBuilder<PaymentFileEntity> b)
    {
        b.ToTable("PaymentFiles");
        b.HasKey(x => x.FileId);
        b.Property(x => x.ClientId).HasMaxLength(35).IsRequired();
        b.Property(x => x.ExternalFileId).HasMaxLength(35).IsRequired();
        b.Property(x => x.BlobUri).HasMaxLength(512).IsRequired();
        b.Property(x => x.Sha256).HasMaxLength(64).IsRequired();
        b.Property(x => x.ReceivedAt).IsRequired();
        b.Property(x => x.ArchivedAt);
        b.HasIndex(x => new { x.ClientId, x.ExternalFileId }).IsUnique()
            .HasDatabaseName("UX_PaymentFiles_Client_ExternalFile");
        b.HasIndex(x => new { x.ClientId, x.Sha256 }).IsUnique()
            .HasDatabaseName("UX_PaymentFiles_Client_Sha256");
    }
}