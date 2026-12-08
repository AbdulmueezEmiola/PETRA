using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Petra.Infrastructure.Persistence.Entities;

namespace Petra.Infrastructure.Persistence.Configurations;

public sealed class ExpectedPaymentConfiguration : IEntityTypeConfiguration<ExpectedPaymentEntity>
{
    public void Configure(EntityTypeBuilder<ExpectedPaymentEntity> b)
    {
        b.ToTable("ExpectedPayments");
        b.HasKey(x => new { x.ClientId, x.EndToEndId });

        b.Property(x => x.ClientId).HasMaxLength(35).IsRequired();
        b.Property(x => x.EndToEndId).HasMaxLength(35).IsRequired();
        b.Property(x => x.Amount).HasColumnType("decimal(18,2)").IsRequired();
        b.Property(x => x.Currency).HasMaxLength(3).IsRequired();
        b.HasData(
            new ExpectedPaymentEntity
            {
                ClientId = "ACME",
                EndToEndId = "INV-1001",
                Amount = 1250.00m,
                Currency = "EUR",
            },
            new ExpectedPaymentEntity
            {
                ClientId = "ACME",
                EndToEndId = "INV-1002",
                Amount = 980.50m,
                Currency = "EUR",
            }
        );
    }
}