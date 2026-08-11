using Microsoft.EntityFrameworkCore;
using Orleans.Runtime.Placement;
using OrleansBanking.Data;
using OrleansBanking.Models;
using Microsoft.Extensions.Logging;

namespace OrleansBanking.Grains;

public class BankAccountGrain : Grain<BankAccountState>, IBankAccountGrain
{
    private readonly IDbContextFactory<BankDbContext> _dbContextFactory;
    private readonly ILogger<BankAccountGrain> _logger;

    public BankAccountGrain(
        IDbContextFactory<BankDbContext> dbContextFactory,
        ILogger<BankAccountGrain> logger)
    {
        _dbContextFactory = dbContextFactory;
        _logger = logger;
    }

    public override async Task OnActivateAsync(CancellationToken cancellationToken)
    {
        await base.OnActivateAsync(cancellationToken);

        // Khởi tạo state mới nếu chưa tồn tại
        if (State.Version == 0 && State.CreatedUtc == default)
        {
            State.CreatedUtc = DateTime.UtcNow;
            State.LastUpdatedUtc = DateTime.UtcNow;
            State.Status = "Active";
            await WriteStateAsync();
            
            _logger.LogInformation(
                "Grain activated: AccountId={AccountId}, Version={Version}",
                this.GetPrimaryKeyString(), State.Version);
        }
    }

    public async Task Deposit(decimal amount)
    {
        var accountId = this.GetPrimaryKeyString();
        
        // Validation
        if (amount <= 0)
        {
            _logger.LogWarning("Invalid deposit amount: {Amount} for account {AccountId}", amount, accountId);
            throw new ArgumentException("Số tiền nạp phải lớn hơn 0", nameof(amount));
        }

        if (State.Status != "Active")
        {
            _logger.LogWarning("Deposit rejected: Account {AccountId} status is {Status}", accountId, State.Status);
            throw new InvalidOperationException($"Không thể thực hiện giao dịch. Trạng thái tài khoản: {State.Status}");
        }

        try
        {
            State.PendingTransactionCount++;
            
            var oldBalance = State.Balance;
            State.Balance += amount;
            State.Version++;
            State.LastUpdatedUtc = DateTime.UtcNow;
            
            await WriteStateAsync();
            
            _logger.LogInformation(
                "Deposit successful: AccountId={AccountId}, Amount={Amount}, OldBalance={OldBalance}, NewBalance={NewBalance}, Version={Version}",
                accountId, amount, oldBalance, State.Balance, State.Version);

            // Log transaction vào EF Core DB (audit/history)
            await LogTransactionAsync("Deposit", null, amount, State.Balance);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Deposit failed for account {AccountId}, Amount={Amount}", accountId, amount);
            throw;
        }
        finally
        {
            State.PendingTransactionCount--;
        }
    }
    public Task MigrateToSilo(SiloAddress targetSilo)
    {
        RequestContext.Set(IPlacementDirector.PlacementHintKey, targetSilo);
        this.MigrateOnIdle();
        return Task.CompletedTask;
    }
    public async Task Withdraw(decimal amount)
    {
        var accountId = this.GetPrimaryKeyString();
        
        // Validation
        if (amount <= 0)
        {
            _logger.LogWarning("Invalid withdraw amount: {Amount} for account {AccountId}", amount, accountId);
            throw new ArgumentException("Số tiền rút phải lớn hơn 0", nameof(amount));
        }

        if (State.Status != "Active")
        {
            _logger.LogWarning("Withdraw rejected: Account {AccountId} status is {Status}", accountId, State.Status);
            throw new InvalidOperationException($"Không thể thực hiện giao dịch. Trạng thái tài khoản: {State.Status}");
        }

        if (State.Balance < amount)
        {
            _logger.LogWarning(
                "Insufficient balance: AccountId={AccountId}, Balance={Balance}, WithdrawAmount={Amount}",
                accountId, State.Balance, amount);
            throw new InvalidOperationException(
                $"Không đủ số dư. Số dư hiện tại: {State.Balance:N2}, Số tiền cần rút: {amount:N2}");
        }

        try
        {
            State.PendingTransactionCount++;
            
            var oldBalance = State.Balance;
            State.Balance -= amount;
            State.Version++;
            State.LastUpdatedUtc = DateTime.UtcNow;
            
            await WriteStateAsync();
            
            _logger.LogInformation(
                "Withdraw successful: AccountId={AccountId}, Amount={Amount}, OldBalance={OldBalance}, NewBalance={NewBalance}, Version={Version}",
                accountId, amount, oldBalance, State.Balance, State.Version);

            // Log transaction vào EF Core DB
            await LogTransactionAsync("Withdraw", null, amount, State.Balance);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Withdraw failed for account {AccountId}, Amount={Amount}", accountId, amount);
            throw;
        }
        finally
        {
            State.PendingTransactionCount--;
        }
    }

    public async Task TransferTo(string targetAccountId, decimal amount)
    {
        var sourceAccountId = this.GetPrimaryKeyString();
        var transactionId = Guid.NewGuid().ToString();
        
        _logger.LogInformation(
            "Transfer initiated: TransactionId={TransactionId}, From={FromAccountId}, To={ToAccountId}, Amount={Amount}",
            transactionId, sourceAccountId, targetAccountId, amount);

        // Validation
        if (string.IsNullOrWhiteSpace(targetAccountId))
        {
            throw new ArgumentException("Target account ID không hợp lệ", nameof(targetAccountId));
        }

        if (amount <= 0)
        {
            throw new ArgumentException("Số tiền chuyển phải lớn hơn 0", nameof(amount));
        }

        if (sourceAccountId == targetAccountId)
        {
            throw new InvalidOperationException("Không thể chuyển tiền cho chính mình");
        }

        // Bước 1: Withdraw từ tài khoản nguồn
        await Withdraw(amount);
        State.LastTransactionId = transactionId;
        await WriteStateAsync();
        
        _logger.LogInformation(
            "Step 1 completed: Withdrawn {Amount} from {SourceAccountId}. TransactionId={TransactionId}",
            amount, sourceAccountId, transactionId);

        try
        {
            // Bước 2: Deposit vào tài khoản đích
            var targetGrain = GrainFactory.GetGrain<IBankAccountGrain>(targetAccountId);
            await targetGrain.Deposit(amount);
            
            _logger.LogInformation(
                "Step 2 completed: Deposited {Amount} to {TargetAccountId}. TransactionId={TransactionId}",
                amount, targetAccountId, transactionId);

            // Bước 3: Log transaction (idempotent operation)
            await LogTransactionAsync("Transfer", targetAccountId, amount, State.Balance, transactionId);
            
            _logger.LogInformation(
                "Transfer completed successfully: TransactionId={TransactionId}, From={FromAccountId}, To={ToAccountId}, Amount={Amount}",
                transactionId, sourceAccountId, targetAccountId, amount);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Step 2 failed: Cannot deposit to target account {TargetAccountId}. TransactionId={TransactionId}",
                targetAccountId, transactionId);

            try
            {
                // Bước rollback: Hoàn lại số tiền đã rút
                await Deposit(amount);
                _logger.LogInformation(
                    "Rollback completed: Refunded {Amount} to {SourceAccountId}. TransactionId={TransactionId}",
                    amount, sourceAccountId, transactionId);
            }
            catch (Exception rollbackEx)
            {
                _logger.LogCritical(
                    rollbackEx,
                    "ROLLBACK FAILED: Could not refund {Amount} to {SourceAccountId}. TransactionId={TransactionId}",
                    amount, sourceAccountId, transactionId);
                
                // Khẩn cấp - gửi cảnh báo đến monitoring system
                // Trong production, cần gọi alerting system ở đây
            }

            throw new InvalidOperationException(
                $"Chuyển tiền thất bại. Số tiền {amount:N2} đã được hoàn lại vào tài khoản {sourceAccountId}.",
                ex);
        }
    }

    public Task<decimal> GetBalance() => Task.FromResult(State.Balance);

    // Ghi log giao dịch vào DB quan hệ (EF Core) - audit/history
    private async Task LogTransactionAsync(
        string type, 
        string? targetAccountId, 
        decimal amount, 
        decimal balanceAfter,
        string? transactionId = null)
    {
        var accountId = this.GetPrimaryKeyString();
        transactionId ??= Guid.NewGuid().ToString();
        
        using var dbContext = await _dbContextFactory.CreateDbContextAsync();
        
        var existingLog = await dbContext.Transactions
            .Where(t => t.TransactionId == transactionId)
            .FirstOrDefaultAsync();

        if (existingLog != null)
        {
            _logger.LogInformation(
                "Transaction already logged: TransactionId={TransactionId}, Type={Type}, Amount={Amount}",
                transactionId, type, amount);
            return; // Idempotent - bỏ qua nếu đã có
        }

        try
        {
            dbContext.Transactions.Add(new Transaction
            {
                TransactionId = transactionId,
                AccountId = accountId,
                TargetAccountId = targetAccountId,
                Amount = amount,
                Type = type,
                CreatedAt = DateTime.UtcNow,
                BalanceAfter = balanceAfter,
                Status = "Completed"
            });
            await dbContext.SaveChangesAsync();
            
            _logger.LogInformation(
                "Transaction logged successfully: TransactionId={TransactionId}, Type={Type}, Account={AccountId}, Amount={Amount}",
                transactionId, type, accountId, amount);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to log transaction: TransactionId={TransactionId}, Type={Type}, Account={AccountId}",
                transactionId, type, accountId);
            // Không throw exception - tránh làm fail main transaction
            // Trong production, gửi vào message queue để retry
        }
    }
}
