using CryptoPortfolioTracker.Configuration;
using CryptoPortfolioTracker.Infrastructure;
using CryptoPortfolioTracker.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CryptoPortfolioTracker.Tests;

public sealed class TransactionTestFixture
{
    private readonly string _chartsFolder = Path.Combine(Path.GetTempPath(), $"CPT-Edit-Test-{Guid.NewGuid()}");

    public IAppConstants AppConstants
    {
        get;
    }
    private readonly SqliteConnection _connection;
    //private readonly PortfolioContext _context;

    public TransactionTestFixture()
    {
        Directory.CreateDirectory(_chartsFolder);
        AppConstants = new TestAppConstants(_chartsFolder);
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        //var options = new DbContextOptionsBuilder<PortfolioContext>()
        //    .UseSqlite(_connection)
        //    .Options;

       // _context = new PortfolioContext(options);
        //_context.Database.EnsureCreated();
    }

    public PortfolioContext CreateContext()
    {
        //var options = new DbContextOptionsBuilder<PortfolioContext>()
        //    .UseInMemoryDatabase($"CPT-Edit-{Guid.NewGuid()}")
        //    .Options;
        var options = new DbContextOptionsBuilder<PortfolioContext>()
            .UseSqlite(_connection)
            .Options;

        var context = new PortfolioContext(options);
        context.Database.EnsureCreated();


        var btc = new Coin
        {
            Name = "Bitcoin",
            Symbol = "BTC",
            Price = 50000,
            ApiId = "bitcoin"
        };
        context.Add(btc);

        var tether = new Coin
        {
            Name = "Tether",
            Symbol = "USDT",
            Price = 1,
            ApiId = "tether"
        };
        context.Add(tether);

        var ethereum = new Coin
        {
            Name = "Ethereum",
            Symbol = "ETH",
            Price = 2000,
            ApiId = "ethereum"
        };
        context.Add(ethereum);

        var mainAccount = new Account("Main Account");

        context.Accounts.Add(mainAccount);

        //*** also create assets for them
        var assetBitcoinMain = AssetBuilder.Create()
            .WithAccount(mainAccount)
            .WithCoin(btc)
            .Build();
        context.Assets.Add(assetBitcoinMain);

        var assetTetherMain = AssetBuilder.Create()
            .WithAccount(mainAccount)
            .WithCoin(tether)
            .Build();
        context.Assets.Add(assetTetherMain);

        var assetEthereumMain = AssetBuilder.Create()
            .WithAccount(mainAccount)
            .WithCoin(ethereum)
            .Build();
        context.Assets.Add(assetEthereumMain);

        context.SaveChanges();
        return context;
    }

    private sealed class TestAppConstants : IAppConstants
    {
        public TestAppConstants(string chartsFolder)
        {
            ChartsFolder = chartsFolder;
        }

        public string ChartsFolder
        {
            get;
        }
    }
}
