using Microsoft.EntityFrameworkCore;
using OrleansBanking.Models;

namespace OrleansBanking.Data;

/// <summary>
/// DbContext cho業務逻辑: BankAccount, Transaction.
/// </summary>
public class BankDbContext : DbContext
{
    public BankDbContext(DbContextOptions<BankDbContext> options) : base(options) { }

    public DbSet<BankAccountEntity> Accounts => Set<BankAccountEntity>();
    public DbSet<Transaction> Transactions => Set<Transaction>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<BankAccountEntity>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).IsRequired().HasMaxLength(100);
            entity.Property(e => e.Balance).HasPrecision(18, 2);
            entity.Property(e => e.CreatedAt).IsRequired();
            entity.Property(e => e.UpdatedAt).IsRequired();
        });

        modelBuilder.Entity<Transaction>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).ValueGeneratedOnAdd();
            entity.Property(e => e.TransactionId).HasMaxLength(50);
            entity.Property(e => e.AccountId).IsRequired().HasMaxLength(100);
            entity.Property(e => e.TargetAccountId).HasMaxLength(100);
            entity.Property(e => e.Amount).HasPrecision(18, 2);
            entity.Property(e => e.Type).IsRequired().HasMaxLength(20);
            entity.Property(e => e.CreatedAt).IsRequired();
            entity.Property(e => e.BalanceAfter).HasPrecision(18, 2);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(20);
            entity.Property(e => e.ErrorMessage).HasMaxLength(500);
            entity.HasIndex(e => new { e.AccountId, e.CreatedAt });
            entity.HasIndex(e => e.TransactionId).IsUnique().HasFilter("[TransactionId] IS NOT NULL");
        });
    }
}
