using Orleans;

namespace OrleansBanking.Grains;

public interface IBankAccountGrain : IGrainWithStringKey
{
    Task Deposit(decimal amount);
    Task Withdraw(decimal amount);
    Task TransferTo(string targetAccountId, decimal amount);
    Task<decimal> GetBalance();
}
