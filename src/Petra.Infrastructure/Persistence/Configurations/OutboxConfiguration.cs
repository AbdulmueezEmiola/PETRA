using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Petra.Infrastructure.Persistence.Entities;

namespace Petra.Infrastructure.Persistence.Configurations;

public sealed class OutboxConfiguration : IEntityTypeConfiguration<OutboxEntity>
{
    public void Configure(EntityTypeBuilder<OutboxEntity> b)
    {
        b.ToTable("Outbox");
        b.HasKey(x => x.EventId);
        b.Property(x => x.Sequence).UseIdentityColumn().IsRequired();
        b.Property(x => x.Topic).HasMaxLength(64).IsRequired();
        b.Property(x => x.Key).HasMaxLength(64).IsRequired();
        b.Property(x => x.Payload).IsRequired();
        b.Property(x => x.TraceContext).HasMaxLength(512);
        b.Property(x => x.OccurredAt).IsRequired();
        b.Property(x => x.PublishedAt);
        b.HasIndex(x => x.Sequence).IsUnique().HasDatabaseName("UX_Outbox_Sequence");
        b.HasIndex(x => x.PublishedAt).HasDatabaseName("IX_Outbox_PublishedAt");
    }
}