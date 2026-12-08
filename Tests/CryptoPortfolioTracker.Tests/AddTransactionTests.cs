using CryptoPortfolioTracker.Configuration;
using CryptoPortfolioTracker.Enums;
using CryptoPortfolioTracker.Infrastructure;
using CryptoPortfolioTracker.Models;
using CryptoPortfolioTracker.Services;
using Microsoft.EntityFrameworkCore;
using CryptoPortfolioTracker.Tests.Helpers;



namespace CryptoPortfolioTracker.Tests;

public class AddTransactionTests : IDisposable

{
    private readonly PortfolioContext _context;
    private readonly TransactionService _service;
    private readonly TransactionTestFixture _fixture;

    private readonly string testChartsFolder = Path.Combine(Path.GetTempPath(), $"CPT-Test-{Guid.NewGuid()}");
    private readonly TransactionTestDataFactory testData = new();

    private readonly IAppConstants testAppConstants;
    private sealed class TestAppConstants : IAppConstants
    {
        public TestAppConstants(string chartsFolder)
        {
            ChartsFolder = chartsFolder;
        }

        public string ChartsFolder { get; }
    }

    private string[] apiIds = { "bitcoin", "ethereum", "ripple", "chainlink", "euro-coin", "tether", "ExchangeRates" };

    public AddTransactionTests()
    {
        AppConstants.GetAppEnvironmentals();
        _fixture = new TransactionTestFixture();
        _context = _fixture.CreateContext();
        _service = new TransactionService(new AppState { Context = _context }, _fixture.AppConstants);
        SetupMarketCharts(apiIds, testChartsFolder);

    }


    [Fact]
    public async Task AddDeposit_ShouldStoreTransactionMutationAndIncreaseAsset()
    {
        await TransactionTestDataFactory.AddAccountAsync(_context, _service, "Deposit Account");
        var result = await TransactionTestDataFactory.AddDepositOrWithdrawAsync(_context, _service, TransactionKind.Deposit, "Bitcoin", "Deposit Account", quantity: 1, price: 50000);
        Assert.True(result.IsSuccess);

        var transactionId = result.Match(Succ: value => value, Fail: error => throw new Exception(error.Message));

        Assert.True(transactionId > 0);

        var storedTransaction = await ReloadTransactionAsync(transactionId);

        Assert.Single(storedTransaction.Mutations);

        var storedMutation = storedTransaction.Mutations.Single();
        Assert.Equal(1, storedMutation.Qty);
        Assert.Equal(50_000, storedMutation.Price);
        Assert.Equal(TransactionKind.Deposit, storedMutation.Type);

        var storedAsset = await ReloadAssetAsync("Bitcoin", "Deposit Account");

        Assert.Equal(1, storedAsset.Qty);
        Assert.Equal(50_000, storedAsset.AverageCostPrice);
    }

    [Fact]
    public async Task AddMultipleBuys_ShouldCalculateWeightedAverageCost()
    {
        await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Tether", "Main Account" , quantity: 1000, averageCostPrice: 1000);
        var result = await TransactionTestDataFactory.AddBuySellOrConvertAsync(_context, _service, TransactionKind.Buy , "Tether", "Main Account" , quantityFrom: 100, priceFrom: 100, "Bitcoin", "Main Account", quantityTo: 0.002, priceTo: 50000);
        Assert.True(result.IsSuccess);

        result = await TransactionTestDataFactory.AddBuySellOrConvertAsync(_context, _service, TransactionKind.Buy, "Tether", "Main Account" , quantityFrom: 100, priceFrom: 100, "Bitcoin", "Main Account", quantityTo: 0.0025, priceTo: 40000);
        Assert.True(result.IsSuccess);

        var asset = await _context.Assets.SingleAsync(x => x.Coin.Name == "Bitcoin" && x.Account.Name == "Main Account");
        Assert.Equal(0.0045, asset.Qty, 4);
        Assert.Equal(44444.4444, asset.AverageCostPrice,3);
    }

    [Fact]
    public async Task SellPart_ShouldReduceQuantityAndKeepAverageCost()
    {
        await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Bitcoin", "Main Account", quantity: 0.02, averageCostPrice: 50000);
        var result = await TransactionTestDataFactory.AddBuySellOrConvertAsync(_context, _service, TransactionKind.Sell, "Bitcoin", "Main Account", quantityFrom: 0.015, priceFrom: 40000, "Tether", "Main Account", quantityTo: 600, priceTo: 1);

        Assert.True(result.IsSuccess);

        var asset = await _context.Assets.SingleAsync(x => x.Coin.Name == "Bitcoin" && x.Account.Name == "Main Account");
        Assert.Equal(0.005, asset.Qty, 8);
        Assert.Equal(50000, asset.AverageCostPrice);
    }

    [Fact]
    public async Task SellMoreThanHeld_ShouldNotStoreTransaction()
    {
        await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Bitcoin", "Main Account", quantity: 0.02, averageCostPrice: 50000);
        var result = await TransactionTestDataFactory.AddBuySellOrConvertAsync(_context, _service, TransactionKind.Sell, "Bitcoin", "Main Account", quantityFrom: 0.03, priceFrom: 40000, "Tether", "Main Account", quantityTo: 1200, priceTo: 1);
        Assert.False(result.IsSuccess);

        var asset = await _context.Assets.SingleAsync(x => x.Coin.Name == "Bitcoin" && x.Account.Name == "Main Account");
        Assert.Equal(0.02, asset.Qty);
        Assert.Equal(50000, asset.AverageCostPrice);
        Assert.Equal(0, await _context.Transactions.CountAsync());
    }

    [Fact]
    public async Task InvalidTransaction_ShouldNotStoreAnything()
    {
        var invalidTransaction = new Transaction
        {
            TimeStamp = DateTime.UtcNow,
            Mutations = Array.Empty<Mutation>()
        };

        var result = await _service.AddTransaction(invalidTransaction);

        Assert.False(result.IsSuccess);
        Assert.Equal(0, await _context.Transactions.CountAsync());
        Assert.Equal(0, await _context.Mutations.CountAsync());
    }

    [Fact]
    public async Task BuyBitcoinAcrossAccounts_ShouldTransferTetherOutAndBitcoinIn()
    {
        //Buy Bitcoin from Main Account into Account B
        await TransactionTestDataFactory.AddAccountAsync(_context, _service, "Account B");
        await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Tether", "Main Account", quantity: 1000, averageCostPrice: 1);
        var result = await TransactionTestDataFactory.AddBuySellOrConvertAsync(_context, _service, TransactionKind.Buy, "Tether", "Main Account", quantityFrom: 500, priceFrom: 1, "Bitcoin", "Account B", quantityTo: 0.01, priceTo: 50000);
        Assert.True(result.IsSuccess);

        var tetherAsset = await ReloadAssetAsync("Tether", "Main Account");
        var bitcoinAsset = await ReloadAssetAsync("Bitcoin", "Account B");     

        Assert.Equal(500, tetherAsset.Qty);
        Assert.Equal(1, tetherAsset.AverageCostPrice);
        Assert.Equal(0.01, bitcoinAsset.Qty);
        Assert.Equal(50_000, bitcoinAsset.AverageCostPrice);
    }

    [Fact]
    public async Task TransferBitcoin_ShouldMoveQuantityBetweenAccounts()
    {
        await TransactionTestDataFactory.AddAccountAsync(_context, _service, "Destination Account");
        await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Bitcoin", "Main Account", quantity: 2, averageCostPrice: 40000);
        var result = await TransactionTestDataFactory.AddTransferAsync(_context, _service, "Bitcoin", "Main Account", "Destination Account", quantity: 0.5, price: 50000);
        Assert.True(result.IsSuccess);

        var accountAAsset = await ReloadAssetAsync("Bitcoin" ,"Main Account");   
        var accountBAsset = await ReloadAssetAsync("Bitcoin", "Destination Account");   
        
        Assert.Equal(1.5, accountAAsset.Qty);
        Assert.Equal(0.5, accountBAsset.Qty);
    }


    [Fact]
    public async Task ConvertHalfBitcoinToEthereum_ShouldUpdateBothAssets()
    {
        await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Bitcoin", "Main Account", quantity: 1, averageCostPrice: 40000);
        await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Ethereum", "Main Account", quantity: 2, averageCostPrice: 2000);
        var result = await TransactionTestDataFactory.AddBuySellOrConvertAsync(_context, _service, TransactionKind.Convert, "Bitcoin", "Main Account", quantityFrom: 0.5, priceFrom: 50000, "Ethereum", "Main Account", quantityTo: 10, priceTo: 2500);
        Assert.True(result.IsSuccess);

        var bitcoinAsset = await ReloadAssetAsync("Bitcoin", "Main Account");
        var ethereumAsset = await ReloadAssetAsync("Ethereum", "Main Account");
        
        Assert.Equal(0.5, bitcoinAsset.Qty);
        Assert.Equal(40_000, bitcoinAsset.AverageCostPrice);

        Assert.Equal(12, ethereumAsset.Qty);
        Assert.Equal(2416.666667, ethereumAsset.AverageCostPrice, precision: 6);
    }

    [Theory]
    [InlineData(TransactionKind.Convert)]
    [InlineData(TransactionKind.Buy)]
    [InlineData(TransactionKind.Sell)]
    public async Task AddTwoAssetTransactionWithFee_ShouldStoreThreeMutationsAndUpdateAssets(TransactionKind kind)
    {
        await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Bitcoin", "Main Account", quantity: 1, averageCostPrice: 40000);
        await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Tether", "Main Account", quantity: 100, averageCostPrice: 1);
        var result = await TransactionTestDataFactory.AddBuySellOrConvertAsync(_context, _service, kind, "Bitcoin", "Main Account", quantityFrom: 0.5, priceFrom: 50000, "Ethereum", "Main Account", quantityTo: 10, priceTo: 2500, coinNameFee: "Tether", feeQty: 25);
        Assert.True(result.IsSuccess);

        Assert.Equal(3, await _context.Mutations.CountAsync());

        var mutations = _context.Mutations.OrderBy(x => x.Type).ToList();

        Assert.Equal(kind, mutations[0].Type);
        Assert.Equal(kind, mutations[1].Type);
        Assert.Equal(TransactionKind.Fee, mutations[2].Type);

        var btc = await ReloadAssetAsync("Bitcoin", "Main Account");
        var usdt = await ReloadAssetAsync("Tether", "Main Account");
        var ethereum = await ReloadAssetAsync("Ethereum", "Main Account");


        Assert.Equal(0.5, btc.Qty);
        Assert.Equal(10, ethereum.Qty);
        Assert.Equal(75, usdt.Qty);
        Assert.Contains(await _context.Mutations.ToListAsync(),
            x => x.Type == TransactionKind.Fee &&
                 x.Direction == MutationDirection.Out &&
                 x.Qty == 25);
    }

    [Theory]
    [InlineData(TransactionKind.Convert)]
    [InlineData(TransactionKind.Buy)]
    [InlineData(TransactionKind.Sell)]
    public async Task AddTwoAssetTransactionWithTransferAndFee_ShouldStoreThreeMutationsAndUpdateAssets(TransactionKind kind)
    {
        await TransactionTestDataFactory.AddAccountAsync(_context, _service, "Destination Account");
        await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Bitcoin", "Main Account", quantity: 1, averageCostPrice: 40000);
        await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Tether", "Main Account", quantity: 100, averageCostPrice: 1);
        var result = await TransactionTestDataFactory.AddBuySellOrConvertAsync(_context, _service, kind, "Bitcoin", "Main Account", quantityFrom: 0.5, priceFrom: 50000, "Ethereum", "Destination Account", quantityTo: 10, priceTo: 2500, coinNameFee: "Tether", feeQty: 25);
        Assert.True(result.IsSuccess);

        Assert.Equal(3, await _context.Mutations.CountAsync());

        var mutations = _context.Mutations.OrderBy(x => x.Type).ToList();

        Assert.Equal(kind, mutations[0].Type);
        Assert.Equal(TransactionKind.Transfer, mutations[1].Type);
        Assert.Equal(TransactionKind.Fee, mutations[2].Type);

        var btc = await ReloadAssetAsync("Bitcoin", "Main Account");
        var usdt = await ReloadAssetAsync("Tether", "Main Account");
        var ethereum = await ReloadAssetAsync("Ethereum", "Destination Account");

        Assert.Equal(0.5, btc.Qty);
        Assert.Equal(10, ethereum.Qty);
        Assert.Equal(75, usdt.Qty);
        Assert.Contains(await _context.Mutations.ToListAsync(),
            x => x.Type == TransactionKind.Fee &&
                 x.Direction == MutationDirection.Out &&
                 x.Qty == 25);
    }


    [Fact]
    public async Task AddTransferWithFee_ShouldUpdateSourceFeeAndBothAccounts()
    {
        await TransactionTestDataFactory.AddAccountAsync(_context, _service, "Destination Account");
        await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Bitcoin", "Main Account", quantity: 2, averageCostPrice: 40000);
        await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Tether", "Main Account", quantity: 100, averageCostPrice: 1);
        var result = await TransactionTestDataFactory.AddTransferAsync(_context, _service, "Bitcoin", "Main Account", "Destination Account", quantity: 0.5, price: 50000, coinNameFee: "Tether", feeQty: 25);
        Assert.True(result.IsSuccess);

        var btcMain = await ReloadAssetAsync("Bitcoin", "Main Account");
        var btcDestination = await ReloadAssetAsync("Bitcoin", "Destination Account");
        var usdt = await ReloadAssetAsync("Tether", "Main Account");

        Assert.Equal(1.5, btcMain.Qty);
        Assert.Equal(0.5, btcDestination.Qty);
        Assert.Equal(75, usdt.Qty);
    }

    [Fact]
    public async Task AddFee_WhenFeeBalanceIsInsufficient_ShouldRollbackEverything()
    {
        await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Bitcoin", "Main Account", quantity: 1, averageCostPrice: 40000);
        await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Ethereum", "Main Account", quantity: 2, averageCostPrice: 2000);
        var result = await TransactionTestDataFactory.AddBuySellOrConvertAsync(_context, _service, TransactionKind.Convert, "Bitcoin", "Main Account", quantityFrom: 0.5, priceFrom: 50000, "Ethereum", "Main Account", quantityTo: 10, priceTo: 2500, coinNameFee: "Bitcoin", feeQty: 0.6);
        Assert.False(result.IsSuccess);

        var bitcoinAsset = await ReloadAssetAsync("Bitcoin", "Main Account");
        var ethereumAsset = await ReloadAssetAsync("Ethereum", "Main Account");

        Assert.Equal(0, await _context.Transactions.CountAsync());
        Assert.Equal(1, bitcoinAsset.Qty);
        Assert.Equal(2, ethereumAsset.Qty);
    }


    /// HELPERS ///


    private async Task<Transaction> ReloadTransactionAsync(int id)
    {
        _context.ChangeTracker.Clear();
        return await _context.Transactions
            .Include(x => x.Mutations)
            .ThenInclude(x => x.Asset)
            .ThenInclude(x => x.Coin)
            .Include(x => x.Mutations)
            .ThenInclude(x => x.Asset)
            .ThenInclude(x => x.Account)
            .SingleAsync(x => x.Id == id);
    }

    private async Task<Asset> ReloadAssetAsync(string coinName, string accountName)
    {
        _context.ChangeTracker.Clear();

        var asset = await _context.Assets
            .Include(x => x.Coin)
            .Include(x => x.Account)
            .Where(x => EF.Functions.Collate(x.Coin.Name, "NOCASE") == coinName && x.Account.Name == accountName)
            .SingleAsync();

        return asset;
    }

    public void Dispose() => _context.Dispose();

    private void SetupMarketCharts(string[] coinApiIds, string testChartsFolder)
    {
        Directory.CreateDirectory(testChartsFolder);

        var sourceFolder = Path.Combine(AppConstants.AppDataPath, "MarketCharts");

        foreach (var coinApiId in coinApiIds)
        {
            var fileName = $"MarketChart_{coinApiId}.json";

            var source = Path.Combine(sourceFolder, fileName);
            var destination = Path.Combine(testChartsFolder, fileName);

            if (File.Exists(source))
            {
                File.Copy(source, destination, overwrite: true);
            }
        }

        AppConstants.ChartsFolder = testChartsFolder;
    }


}