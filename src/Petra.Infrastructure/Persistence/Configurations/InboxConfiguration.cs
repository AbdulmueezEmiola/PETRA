using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Petra.Infrastructure.Persistence.Entities;

namespace Petra.Infrastructure.Persistence.Configurations;

public sealed class InboxConfiguration : IEntityTypeConfiguration<InboxEntity>
{
    public void Configure(EntityTypeBuilder<InboxEntity> b)
    {
        b.ToTable("Inbox");
        b.HasKey(x => new { x.Consumer, x.EventId });

        b.Property(x => x.Consumer).HasMaxLength(32).IsRequired();
        b.Property(x => x.ProcessedAt).IsRequired();

        b.HasIndex(x => x.ProcessedAt);
    }
}