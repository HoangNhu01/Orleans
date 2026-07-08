namespace OrleansBanking.Models;

public class BankAccountEntity
{
    public string Id { get; set; } = string.Empty;
    public decimal Balance { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
