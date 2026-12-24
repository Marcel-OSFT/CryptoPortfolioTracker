namespace CryptoPortfolioTracker.Models;

public class BalanceCalculationStatus
{
    public int CoinId { get; set; }

    public bool IsDirty { get; set; }

    public DateOnly? DirtyFromDate { get; set; }

    // Navigation property
    public Coin Coin { get; set; }
}