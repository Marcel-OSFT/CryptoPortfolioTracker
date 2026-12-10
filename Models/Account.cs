using System.ComponentModel.DataAnnotations;

namespace CryptoPortfolioTracker.Models;

public partial class Account : BaseModel
{
    [ObservableProperty] public partial string About { get; set; }

    //*** Navigation property
    [ObservableProperty] public partial ICollection<Asset> Assets { get; set; }

    //******* Public Properties
    [Key]
    public int Id { get; set; }

    //*** Set To NotMapped in EntityTypeBuilder
    [ObservableProperty] public partial bool IsHoldingAsset { get; set; } = false;

    [ObservableProperty] public partial string Name { get; set; }

    //*** Set To NotMapped in EntityTypeBuilder
    [ObservableProperty] public partial double TotalValue { get; set; } = 0;

    public Account(string name = "")
    {
        Name = name;
        About = string.Empty;
        Assets = new List<Asset>();
    }

    public void CalculateTotalValue()
    {
        if (Assets.Count > 0)
        {
            TotalValue = Assets.Sum(x => x.Qty * x.Coin.Price);
        }
        else { TotalValue = 0; }
    }
}