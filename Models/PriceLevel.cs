
using CommunityToolkit.Mvvm.ComponentModel;
using CryptoPortfolioTracker.Enums;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection.Emit;

namespace CryptoPortfolioTracker.Models
{ 
    public partial class PriceLevel : BaseModel
    {
        public PriceLevel()
        {
            Coin = new Coin();
            Note = string.Empty;
        }

        [ObservableProperty] public partial int Id { get; set; }

        [ObservableProperty] public partial PriceLevelType Type { get; set; }

        [ObservableProperty] public partial double Value { get; set; }

        [ObservableProperty] public partial string Note { get; set; }

        [ObservableProperty] public partial PriceLevelStatus Status { get; set; }
        [NotMapped] public double DistanceToValuePerc { get; set; }

        //******* Navigation Properties
        [ObservableProperty] public partial Coin Coin { get; set; }

        partial void OnValueChanged(double oldValue, double newValue)
        {
            if (Coin == null || Coin.Price == 0 || newValue == 0)
            {
                DistanceToValuePerc = 0;
                return;
            }
            var dist = (100 * (Coin.Price - newValue) / Value);
            DistanceToValuePerc = dist;
        }

    }
}
