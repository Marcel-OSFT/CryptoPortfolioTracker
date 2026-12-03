using System;
using System.Text.Json.Serialization;

namespace CryptoPortfolioTracker.Models.Legacy;

public class DataPointV1
{
    public DateOnly Date { get; set; }
    public double Value { get; set; }
}


public class DataPointV2
{
    public DateOnly Date { get; set; }
    public double ValueUsd { get; set; }
    public double ValueEur { get; set; }

}
