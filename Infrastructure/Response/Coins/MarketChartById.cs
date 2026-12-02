
using Newtonsoft.Json;
using System;
using System.IO;
using System.Threading.Tasks;
using System.Text.Json;
using System.Linq;
using System.Collections.Generic;
using CryptoPortfolioTracker.Models;
using System.Diagnostics;
using LanguageExt.Common;
using LanguageExt;


namespace CryptoPortfolioTracker.Infrastructure.Response.Coins;

[Serializable]
public class MarketChartById()
{
    [JsonProperty("prices")]
    public decimal?[][] Prices { get; set; } = [];


    public List<DataPoint> GetPriceList()
    {
        if (Prices == null || Prices.Length == 0) return [];

        var list = new List<DataPoint>();

        for (int i = 0; i < Prices.Length; i++)
        {
            if (Prices[i][0].HasValue && Prices[i][1].HasValue)
            {
                var date = DateTime.UnixEpoch.AddMilliseconds((double)Prices[i][0]!.Value).Date;
                double priceUsd = (double)Prices[i][1]!.Value;
                DateOnly dataPointDate = DateOnly.FromDateTime(date);
                var dataPoint = new DataPoint { Date = dataPointDate, ValueUsd = priceUsd };
                list.Add(dataPoint);
            }
        }

        //remove faulty duplicate enties
        var cleanList = list.GroupBy(x => x.Date).Select(g => g.First()).OrderBy(t => t.Date).ToList();

        return cleanList;
    }

    public decimal?[][] FillPricesArray(List<DataPoint> list)
    {
        var sortedList = list.OrderBy(x => x.Date.ToDateTime(TimeOnly.Parse("01:00 AM", CultureInfo.InvariantCulture))).ToList();

        Prices = [];

        foreach (var dataPoint in sortedList)
        {
            var date = dataPoint.Date.ToDateTime(TimeOnly.Parse("01:00 AM", CultureInfo.InvariantCulture)).Date;
            var price = dataPoint.ValueUsd;
            Prices = [.. Prices, [(decimal)date.Subtract(DateTime.UnixEpoch).TotalMilliseconds, (decimal)price]];
        }
        return Prices;
    }


    public DateOnly StartDate()
    {
        if (Prices == null || Prices.Length == 0 || !Prices[0][0].HasValue) return DateOnly.MinValue;
        var start = DateTime.UnixEpoch.AddMilliseconds((double)Prices[0][0]!.Value).Date;
        return DateOnly.FromDateTime(start);
    }

    public DateOnly EndDate()
    {
        if (Prices == null || Prices.Length == 0 || !Prices[^1][0].HasValue) return DateOnly.MinValue;
        var end = DateTime.UnixEpoch.AddMilliseconds((double)Prices[^1][0]!.Value).Date;
        return DateOnly.FromDateTime(end);
    }

    public void AddPrices(decimal?[][] prices)
    {
        Prices = Prices is not null ? [.. Prices, .. prices] : prices;
    }


    public void RemoveDuplicateLastDate()
    {
        if (Prices == null || Prices.Length < 2) return;

        //check if both last datapoints have duplicate dates
        //if so then remove the last one

        var mSecLast = Prices[^1][0];
        var mSecPrev = Prices[^2][0];

        if (mSecLast.HasValue && mSecPrev.HasValue)
        {
            var lastDate = DateTime.UnixEpoch.AddMilliseconds((double)mSecLast.Value).Date;
            var prevDate = DateTime.UnixEpoch.AddMilliseconds((double)mSecPrev.Value).Date;

            if (lastDate == prevDate)
            {
                Prices = [.. Prices.SkipLast(1)];
            }
        }
    }


    public async Task SaveMarketChartJson(string coinId)
    {
        if (Prices is not null)
        {
            RemoveDuplicateLastDate();

            var fileName = AppConstants.ChartsFolder + "\\MarketChart_" + coinId + ".json";
            await using FileStream createStream = File.Create(fileName);
            await System.Text.Json.JsonSerializer.SerializeAsync(createStream, Prices);
        }

    }

    public async Task<Either<Error, bool>> LoadMarketChartJson(string coinId)
    {
        var fileName = AppConstants.ChartsFolder + "\\MarketChart_" + coinId + ".json";

        try
        {
            if (File.Exists(fileName) && new FileInfo(fileName).Length > 0)
            {
                await using FileStream openStream = File.OpenRead(fileName);
                Prices = await System.Text.Json.JsonSerializer.DeserializeAsync<decimal?[][]>(openStream);

                CheckAndFixPrices();
                return true;
            }
            return Error.New(new Exception($"MarketChart for {coinId} does not exist"));
        }
        catch (Exception ex)
        {
            return Error.New(ex);
        }
    }


    private void CheckAndFixPrices()
    {
        var priceList = this.GetPriceList();
        var checkedChart = new MarketChartById();

        var startDate = this.StartDate().ToDateTime(TimeOnly.Parse("01:00 AM", CultureInfo.InvariantCulture)).Date;
        var endDate = this.EndDate().ToDateTime(TimeOnly.Parse("01:00 AM", CultureInfo.InvariantCulture)).Date;

        for (DateTime date = startDate; date <= endDate; date = date.AddDays(1))
        {
            var dataPointToCheck = priceList.FirstOrDefault(x => x.Date.ToDateTime(TimeOnly.Parse("01:00 AM", CultureInfo.InvariantCulture)).Date == date.Date);

            if (dataPointToCheck is not null)
            {
                continue; //and check next
            }
            else
            {
                var value = 0.0;
                var adjacent = priceList.FirstOrDefault(x => x.Date.ToDateTime(TimeOnly.Parse("01:00 AM", CultureInfo.InvariantCulture)).Date == date.AddDays(-1).Date);

                if (adjacent is not null)
                {
                    value = adjacent.ValueUsd;
                }
                
                var dataPoint = new DataPoint { Date = DateOnly.FromDateTime(date), ValueUsd = value };
                priceList.Add(dataPoint);
            }
        }

        checkedChart.FillPricesArray(priceList);

    }




}
