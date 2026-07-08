namespace OrleansBanking.Models;

public class Transaction
{
    public long Id { get; set; }
    public string AccountId { get; set; } = string.Empty;
    public string? TargetAccountId { get; set; }
    public decimal Amount { get; set; }
    public string Type { get; set; } = string.Empty; // "Deposit", "Withdraw", "Transfer"
    public DateTime CreatedAt { get; set; }
    public decimal BalanceAfter { get; set; }
}
