namespace OrleansBanking.Grains;

[GenerateSerializer]
public class BankAccountState
{
    [Id(0)]
    public decimal Balance { get; set; }
}