using System.Text.Json.Serialization;

namespace CryptoPortfolioTracker.Models
{
    public class ExchangeRate
    {
        [JsonPropertyName("date")]
        public DateOnly Date { get; set; }

        [JsonPropertyName("rate")]
        public decimal Rate { get; set; }
    }
}
