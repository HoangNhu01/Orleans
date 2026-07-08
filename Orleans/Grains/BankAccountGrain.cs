using Microsoft.EntityFrameworkCore;
using Orleans.Runtime.Placement;
using OrleansBanking.Data;
using OrleansBanking.Models;

namespace OrleansBanking.Grains;

public class BankAccountGrain : Grain<BankAccountState>, IBankAccountGrain
{
    private readonly IDbContextFactory<BankDbContext> _dbContextFactory;

    public BankAccountGrain(IDbContextFactory<BankDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task Deposit(decimal amount)
    {
        if (amount <= 0)
            throw new ArgumentException("Số tiền nạp phải > 0");

        State.Balance += amount;
        await WriteStateAsync(); // Orleans persist balance

        // Log transaction vào EF Core DB (audit/history)
        await LogTransactionAsync("Deposit", null, amount, State.Balance);
    }
    public Task MigrateToSilo(SiloAddress targetSilo)
    {
        RequestContext.Set(IPlacementDirector.PlacementHintKey, targetSilo);
        this.MigrateOnIdle();
        return Task.CompletedTask;
    }
    public async Task Withdraw(decimal amount)
    {
        if (amount <= 0)
            throw new ArgumentException("Số tiền rút phải > 0");
        if (State.Balance < amount)
            throw new InvalidOperationException("Không đủ số dư để thực hiện giao dịch.");

        State.Balance -= amount;
        await WriteStateAsync(); // Orleans persist balance

        // Log transaction vào EF Core DB
        await LogTransactionAsync("Withdraw", null, amount, State.Balance);
    }

    public async Task TransferTo(string targetAccountId, decimal amount)
    {
        // 1. Rút tiền từ tài khoản này
        await Withdraw(amount);

        try
        {
            // 2. Nạp tiền vào tài khoản đích
            var targetGrain = GrainFactory.GetGrain<IBankAccountGrain>(targetAccountId);
            await targetGrain.Deposit(amount);
        }
        catch (Exception ex)
        {
            // 3. Bồi hoàn nếu lỗi
            await Deposit(amount);
            throw new InvalidOperationException(
                $"Chuyển tiền thất bại, đã hoàn lại {amount} vào tài khoản gốc.", ex);
        }
    }

    public Task<decimal> GetBalance() => Task.FromResult(State.Balance);

    // Ghi log giao dịch vào DB quan hệ (EF Core) - audit/history
    private async Task LogTransactionAsync(string type, string? targetAccountId, decimal amount, decimal balanceAfter)
    {
        using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        dbContext.Transactions.Add(new Transaction
        {
            AccountId = this.GetPrimaryKeyString(),
            TargetAccountId = targetAccountId,
            Amount = amount,
            Type = type,
            CreatedAt = DateTime.UtcNow,
            BalanceAfter = balanceAfter
        });
        await dbContext.SaveChangesAsync();
    }
}
