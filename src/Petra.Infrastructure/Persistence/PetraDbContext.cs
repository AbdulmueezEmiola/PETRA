using Microsoft.EntityFrameworkCore;
using Petra.Infrastructure.Persistence.Entities;

namespace Petra.Infrastructure.Persistence;

public sealed class PetraDbContext(DbContextOptions<PetraDbContext> options) : DbContext(options)
{
    public DbSet<PaymentFileEntity> PaymentFiles => Set<PaymentFileEntity>();
    public DbSet<PaymentEntity> Payments => Set<PaymentEntity>();
    public DbSet<OutboxEntity> Outbox => Set<OutboxEntity>();
    public DbSet<InboxEntity> Inbox => Set<InboxEntity>();
    public DbSet<LedgerEntryEntity> LedgerEntries => Set<LedgerEntryEntity>();
    public DbSet<ExpectedPaymentEntity> ExpectedPayments => Set<ExpectedPaymentEntity>();
    public DbSet<ExceptionEntity> Exceptions => Set<ExceptionEntity>();
    public DbSet<ApprovalRequestEntity> ApprovalRequests => Set<ApprovalRequestEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PetraDbContext).Assembly);
    }
}