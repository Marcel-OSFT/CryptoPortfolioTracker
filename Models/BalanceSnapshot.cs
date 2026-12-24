namespace CryptoPortfolioTracker.Models;

public class BalanceSnapshot
{
    public int Id { get; set; }

    public DateOnly SnapshotDate { get; set; }

    public int AccountId { get; set; }
    public int CoinId { get; set; }

    public double Balance { get; set; }

    // Navigation properties
    public Account Account { get; set; }
    public Coin Coin { get; set; }
}