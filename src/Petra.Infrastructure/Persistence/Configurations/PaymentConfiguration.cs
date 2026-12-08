using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Petra.Infrastructure.Persistence.Entities;

namespace Petra.Infrastructure.Persistence.Configurations;

public sealed class PaymentConfiguration : IEntityTypeConfiguration<PaymentEntity>
{
    public void Configure(EntityTypeBuilder<PaymentEntity> b)
    {
        b.ToTable("Payments");
        b.HasKey(x => x.PaymentId);
        b.Property(x => x.Seq).IsRequired();
        b.Property(x => x.EndToEndId).HasMaxLength(35).IsRequired();
        b.Property(x => x.DebtorIban).HasMaxLength(34).IsRequired();
        b.Property(x => x.CreditorIban).HasMaxLength(34).IsRequired();
        b.Property(x => x.Amount).HasColumnType("decimal(18,2)").IsRequired();
        b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        b.Property(x => x.ValueDate).HasColumnType("date").IsRequired();
        b.Property(x => x.Status).HasMaxLength(32).IsRequired();
        b.Property(x => x.RowVersion).IsRowVersion().IsConcurrencyToken();
        b.HasIndex(x => new { x.FileId, x.Seq }).IsUnique()
            .HasDatabaseName("UX_Payments_File_Seq");
        b.HasOne<PaymentFileEntity>().WithMany()
            .HasForeignKey(x => x.FileId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}