using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CryptoPortfolioTracker.Models;

public partial class Narrative : BaseModel
{
    public string About { get; set; }

    //*** Navigation property
    public ICollection<Coin> Coins { get; set; }

    //*** Set To NotMapped in EntityTypeBuilder
    [ObservableProperty] public partial double CostBase { get; set; }

    //******* Public Properties
    [Key]
    public int Id { get; set; }

    //*** Set To NotMapped in EntityTypeBuilder
    [NotMapped] public bool IsHoldingCoins { get; set; }

    public string Name { get; set; }

    //*** Set To NotMapped in EntityTypeBuilder
    public double ProfitLoss { get; set; }

    //*** Set To NotMapped in EntityTypeBuilder
    public double ProfitLossPerc { get; set; }

    //*** Set To NotMapped in EntityTypeBuilder
    [ObservableProperty] public partial double TotalValue { get; set; }

    public Narrative(string name = "")
    {
        Name = name;
        About = string.Empty;
        Coins = new List<Coin>();
    }

    partial void OnCostBaseChanged(double value)
    {
        ProfitLoss = TotalValue - value;
        ProfitLossPerc = 100 * ((TotalValue - value) / value);
    }

    partial void OnTotalValueChanged(double value)
    {
        ProfitLoss = value - CostBase;
        ProfitLossPerc = 100 * ((value - CostBase) / CostBase);
    }
}