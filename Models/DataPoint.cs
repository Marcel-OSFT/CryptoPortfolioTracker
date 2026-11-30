using Newtonsoft.Json;
using System;
using System.Text.Json.Serialization;

namespace CryptoPortfolioTracker.Models;

public class DataPoint
{
    [JsonPropertyName("d")]
    public DateOnly Date { get; set; }
    
    [JsonPropertyName("vu")]
    public double ValueUsd { get; set; }
    
    [JsonPropertyName("ve")]
    public double ValueEur { get; set; }
    public double GetValue(string currency)
    {
        return currency switch
        {
            "usd" => ValueUsd,
            "eur" => ValueEur,
            _ => ValueUsd
        };
    }

}

public class CapitalFlowPoint
{
    public string Year { get; set; }
    public double Value { get; set; }
}
