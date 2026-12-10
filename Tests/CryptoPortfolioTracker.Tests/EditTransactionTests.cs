using System.Xml.Linq;
using CryptoPortfolioTracker.Configuration;
using CryptoPortfolioTracker.Enums;
using CryptoPortfolioTracker.Infrastructure;
using CryptoPortfolioTracker.Models;
using CryptoPortfolioTracker.Services;
using CryptoPortfolioTracker.Tests.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.UI.Xaml.Controls;
using SQLitePCL;
using Xunit;

namespace CryptoPortfolioTracker.Tests;

public sealed class EditTransactionTests : IDisposable
{
    private readonly PortfolioContext _context;
    private readonly TransactionService _service;
    private readonly TransactionTestFixture _fixture;

    public EditTransactionTests()
    {
        _fixture = new TransactionTestFixture();
        _context = _fixture.CreateContext();
        _service = new TransactionService(new AppState { Context = _context }, _fixture.AppConstants);
    }

    public void Dispose() => _context.Dispose();

    [Fact]
    public async Task EditInQuantity_Increase_RecalculatesWeightedAverage()
    {
        var transaction = await SeedInTransactionAsync(
            quantity: 1,
            price: 100,
            note: "Original");

        var edit = CloneTransaction(transaction);
        var mutation = Assert.Single(edit.Mutations);
        mutation.Qty = 2;

        var result = await _service.EditTransaction(edit, transaction);

        Assert.True(result.IsSuccess);
        var asset = await ReloadAssetAsync("Bitcoin", "Main Account");
        Assert.Equal(2, asset.Qty);
        Assert.Equal(100, asset.AverageCostPrice);
    }

    [Fact]
    public async Task EditInQuantity_Decrease_RecalculatesWeightedAverage()
    {
        await SeedInTransactionAsync(1, 100, "First");
        var second = await SeedInTransactionAsync(1, 300, "Second");

        var edit = CloneTransaction(second);
        Assert.Single(edit.Mutations).Qty = 0.5;

        var result = await _service.EditTransaction(edit, second);

        Assert.True(result.IsSuccess);

        var asset = await ReloadAssetAsync("Bitcoin", "Main Account");
        Assert.Equal(1.5, asset.Qty, 6);
        Assert.Equal(166.666666, asset.AverageCostPrice, 5);
    }


    [Fact]
    public async Task EditNoteAndTimeOnly_DoesNotRecalculateAssets()
    {
        var transaction = await SeedInTransactionAsync(2, 100, "Original");
        var originalAsset = await ReloadAssetAsync("Bitcoin", "Main Account");

        var edit = CloneTransaction(transaction);
        edit.Note = "Edited";
        edit.TimeStamp = transaction.TimeStamp.AddDays(1);

        var result = await _service.EditTransaction(edit, transaction);

        Assert.True(result.IsSuccess);

        var persisted = await ReloadTransactionAsync(transaction.Id);
        Assert.Equal("Edited", persisted.Note);
        Assert.Equal(edit.TimeStamp, persisted.TimeStamp);
        Assert.Equal(2, Assert.Single(persisted.Mutations).Qty);

        var asset = await ReloadAssetAsync("Bitcoin", "Main Account");
        Assert.Equal(originalAsset.Qty, asset.Qty);
        Assert.Equal(originalAsset.AverageCostPrice, asset.AverageCostPrice);
    }


    [Fact]
    public async Task InvalidEdit_RollsBackAllChanges()
    {
        await SeedInTransactionAsync(5, 100, "Original");
        var transaction = await _context.Transactions
            .Include(x => x.Mutations)
            .ThenInclude(x => x.Asset)
            .ThenInclude(x => x.Coin)
            .SingleAsync();

        var assetBefore = await ReloadAssetAsync("Bitcoin", "Main Account");
        var mutationQtyBefore = Assert.Single(transaction.Mutations).Qty;
        var noteBefore = transaction.Note;
        var timestampBefore = transaction.TimeStamp;

        var edit = CloneTransaction(transaction);
        edit.Note = "Should roll back";
        edit.TimeStamp = timestampBefore.AddHours(1);
        Assert.Single(edit.Mutations).Qty = -1;

        var result = await _service.EditTransaction(edit, transaction);

        Assert.False(result.IsSuccess);

        var persistedTransaction = await ReloadTransactionAsync(transaction.Id);
        var persistedMutation = Assert.Single(persistedTransaction.Mutations);
        var persistedAsset = await ReloadAssetAsync("Bitcoin", "Main Account");

        Assert.Equal(noteBefore, persistedTransaction.Note);
        Assert.Equal(timestampBefore, persistedTransaction.TimeStamp);
        Assert.Equal(mutationQtyBefore, persistedMutation.Qty);
        Assert.Equal(assetBefore.Qty, persistedAsset.Qty);
        Assert.Equal(assetBefore.AverageCostPrice,
            persistedAsset.AverageCostPrice);
    }

    [Theory]
    [InlineData("TransactionType")]
    [InlineData("CoinA")]
    [InlineData("CoinB")]
    [InlineData("AccountFrom")]
    [InlineData("AccountTo")]
    public async Task EditImmutableField_IsRejected(string field)
    {
        var transaction = await SeedInTransactionAsync(1, 100, "Original");

        var edit = CloneTransaction(transaction);
        edit.Details = new TransactionDetails
        {
            TransactionType = field == "TransactionType"
                ? TransactionKind.Withdraw
                : TransactionKind.Deposit,
            CoinASymbol = field == "CoinA" ? "OTHER" : "BTC",
            CoinAName = field == "CoinA" ? "Other" : "Bitcoin",
            CoinBSymbol = field == "CoinB" ? "OTHER" : "BTC",
            CoinBName = field == "CoinB" ? "Other" : "Bitcoin",
            AccountFrom = field == "AccountFrom" ? "Other Account" : "Main Account",
            AccountTo = field == "AccountTo" ? "Other Account" : "Main Account",
            QtyA = 1,
            PriceA = 100
        };

        // The service currently does not expose immutable-field validation.
        // This test must fail until such validation is implemented.
        var result = await _service.EditTransaction(edit, transaction);

        Assert.False(result.IsSuccess);
        Assert.Equal(1, await _context.Transactions.CountAsync());
    }

    private async Task<Transaction> SeedInTransactionAsync(double quantity, double price, string note)
    {
        var coin = await _context.Coins.SingleAsync(x => x.Name == "Bitcoin");
        var account = await _context.Accounts.SingleAsync(x => x.Name == "Main Account");
        var transaction = await CreateTransaction(TransactionKind.Deposit, MutationDirection.In, coin, account, quantity, price, note);

        var result = await _service.AddTransaction(transaction);
        Assert.True(result.IsSuccess);

        return await _context.Transactions
            .Include(x => x.Mutations)
            .ThenInclude(x => x.Asset)
            .ThenInclude(x => x.Coin)
            .SingleAsync(x => x.Id == result.IfFail(0));
    }

    [Fact]
    public async Task EditOutQuantity_WithinAvailableBalance_Succeeds()
    {
        await SeedInTransactionAsync(5, 100, "Seed");
        var transaction = await SeedWithdrawTransactionAsync(2);

        var edit = CloneTransaction(transaction);
        Assert.Single(edit.Mutations).Qty = 3;

        var result = await _service.EditTransaction(edit, transaction);

        Assert.True(result.IsSuccess);

        var asset = await ReloadBtcAssetAsync();
        Assert.Equal(2, asset.Qty);
        Assert.Equal(100, asset.AverageCostPrice);
    }

    [Fact]
    public async Task EditOutQuantity_BeyondAvailableBalance_RollsBack()
    {
        await SeedInTransactionAsync(5, 100, "Seed");
        var transaction = await SeedWithdrawTransactionAsync(2);

        var edit = CloneTransaction(transaction);
        Assert.Single(edit.Mutations).Qty = 8;

        var result = await _service.EditTransaction(edit, transaction);

        Assert.False(result.IsSuccess);

        var persisted = await ReloadTransactionAsync(transaction.Id);
        Assert.Equal(2, Assert.Single(persisted.Mutations).Qty);

        var asset = await ReloadBtcAssetAsync();
        Assert.Equal(3, asset.Qty);
        Assert.Equal(100, asset.AverageCostPrice);
    }

    [Fact]
    public async Task EditFee_WithinAvailableBalance_Succeeds()
    {
        //await TransactionTestDataFactory.AddAccountAsync(_context, _service, "Destination Account");
        //await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Bitcoin", "Main Account", quantity: 10, averageCostPrice: 100);
        //await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Ethereum", "Main Account", quantity: 5, averageCostPrice: 200);
        //var result = await TransactionTestDataFactory.AddTransferAsync(_context, _service, "Bitcoin", "Main Account", "Destination Account", quantity: 1, price: 100, coinNameFee:"Ethereum", feeQty: 1);
        //Assert.True(result.IsSuccess);

        //var transaction = await ReloadTransactionAsync(result.IfFail(0));
        var transaction = await SeedTransferTransactionAsync(feeQty: 1);
        var edit = CloneTransaction(transaction);

        var feeMutation = edit.Mutations.Single(x => x.Type == TransactionKind.Fee);
        feeMutation.Qty = 2;

        var result = await _service.EditTransaction(edit, transaction);

        Assert.True(result.IsSuccess);

        var persisted = await ReloadTransactionAsync(transaction.Id);
        Assert.Equal(2, persisted.Mutations.Single(x => x.Type == TransactionKind.Fee).Qty);

        var ethAsset = await ReloadEthAssetAsync();
        Assert.Equal(3, ethAsset.Qty);
    }

    [Fact]
    public async Task EditFee_BeyondAvailableBalance_RollsBack()
    {
        var transaction = await SeedTransferTransactionAsync(feeQty: 1);
        var edit = CloneTransaction(transaction);

        var feeMutation = edit.Mutations.Single(x => x.Type == TransactionKind.Fee);
        feeMutation.Qty = 6;

        var result = await _service.EditTransaction(edit, transaction);

        Assert.False(result.IsSuccess);

        var persisted = await ReloadTransactionAsync(transaction.Id);
        Assert.Equal(1, persisted.Mutations.Single(x => x.Type == TransactionKind.Fee).Qty);

        var ethAsset = await ReloadEthAssetAsync();
        Assert.Equal(4, ethAsset.Qty);
    }

    [Fact]
    public async Task EditFeeLessTransaction_AddFee_Succeeds()
    {
        var transaction = await SeedTransferTransactionAsync(feeQty: 0);
        var edit = CloneTransaction(transaction);

        var eth = await _context.Coins.SingleAsync(x => x.Symbol == "ETH");
        var account = await _context.Accounts.SingleAsync(x => x.Name == "Main Account");

        edit.Mutations = edit.Mutations.Concat(new[]  { await CreateMutation(TransactionKind.Fee, MutationDirection.Out, eth, account, quantity: 1, price: 0)  }).ToList();

        var result = await _service.EditTransaction(edit, transaction);

        Assert.True(result.IsSuccess);

        var persisted = await ReloadTransactionAsync(transaction.Id);
        Assert.Equal(1, persisted.Mutations.Count(x => x.Type == TransactionKind.Fee));

        var ethAsset = await ReloadEthAssetAsync();
        Assert.Equal(4, ethAsset.Qty);
    }

    [Fact]
    public async Task EditFeeTransaction_RemoveFee_Succeeds()
    {
        var transaction = await SeedTransferTransactionAsync(feeQty: 1);
        var edit = CloneTransaction(transaction);

        edit.Mutations = edit.Mutations
            .Where(x => x.Type != TransactionKind.Fee)
            .ToList();

        var result = await _service.EditTransaction(edit, transaction);

        Assert.True(result.IsSuccess);

        var persisted = await ReloadTransactionAsync(transaction.Id);
        Assert.DoesNotContain(persisted.Mutations, x => x.Type == TransactionKind.Fee);

        var ethAsset = await ReloadEthAssetAsync();
        Assert.Equal(5, ethAsset.Qty);
    }


    private async Task<Transaction> SeedWithdrawTransactionAsync(double quantity)
    {
        var coin = await _context.Coins.SingleAsync(x => x.Symbol == "BTC");
        var account = await _context.Accounts.SingleAsync(x => x.Name == "Main Account");

        var transaction = await CreateTransaction(
            TransactionKind.Withdraw,
            MutationDirection.Out,
            coin,
            account,
            quantity,
            100,
            "Withdraw");

        var result = await _service.AddTransaction(transaction);
        Assert.True(result.IsSuccess);

        return await ReloadTransactionAsync(result.IfFail(_ => 0));
    }

    private async Task<Transaction> SeedTransferTransactionAsync(double feeQty)
    {
        await TransactionTestDataFactory.AddAccountAsync(_context, _service, "Destination Account");
        await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Bitcoin", "Main Account", quantity: 10, averageCostPrice: 100);
        await TransactionTestDataFactory.SeedAssetAsync(_context, _service, "Ethereum", "Main Account", quantity: 5, averageCostPrice: 200);
        var result = await TransactionTestDataFactory.AddTransferAsync(_context, _service, "Bitcoin", "Main Account", "Destination Account", quantity: 1, price: 100, coinNameFee:"Ethereum", feeQty: feeQty);
        Assert.True(result.IsSuccess);

        var transaction = await ReloadTransactionAsync(result.IfFail(0));

        return transaction;
    }

    private async Task<Asset> ReloadBtcAssetAsync()
    {
        _context.ChangeTracker.Clear();

        return await _context.Assets
            .Include(x => x.Coin)
            .Include(x => x.Account)
            .SingleAsync(x => x.Coin.Symbol == "BTC");
    }

    private async Task<Asset> ReloadEthAssetAsync()
    {
        _context.ChangeTracker.Clear();

        return await _context.Assets
            .Include(x => x.Coin)
            .Include(x => x.Account)
            .SingleAsync(x => x.Coin.Symbol == "ETH");
    }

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

             
    private async Task<Transaction> CreateTransaction(TransactionKind type, MutationDirection direction, Coin coin, Account account, double quantity, double price, string note)
    {
        return new Transaction
        {
            TimeStamp = DateTime.UtcNow,
            Note = note,
            Mutations = new[]
            {
                await CreateMutation(type, direction, coin, account, quantity, price)
            }
        };
    }

    private async Task<Mutation> CreateMutation(TransactionKind type, MutationDirection direction, Coin coin, Account account, double quantity, double price)
    {
        var asset = await _context.Assets.SingleOrDefaultAsync(x => x.Coin == coin && x.Account == account);

        //*** asset does not exist, so set id to 0
        var assetId = asset != null ? asset.Id : 0;

        return MutationBuilder.Create()
            .OfType(type)
            .QtyOf(quantity)
            .PriceOf(price)
            .Direction(direction)
            .WithAsset(a => a
                .WithId(assetId)
                .WithCoin(coin)
                .WithAccount(account))
            .Build();
    }

    private static Transaction CloneTransaction(Transaction transaction)
    {
        var mutations = transaction.Mutations
            .Select(mutation => MutationBuilder.Create()
                .OfType(mutation.Type)
                .QtyOf(mutation.Qty)
                .PriceOf(mutation.Price)
                .Direction(mutation.Direction)
                .WithAsset(asset => asset
                    .WithId(mutation.Asset.Id)
                    .WithCoin(mutation.Asset.Coin)
                    .WithAccount(mutation.Asset.Account))
                .Build())
            .ToList();

        return new Transaction
        {
            Id = transaction.Id,
            TimeStamp = transaction.TimeStamp,
            Note = transaction.Note,
            Mutations = mutations,
            Details = transaction.Details
        };
    }

    private async Task<Asset> ReloadAssetAsync(string coinName, string accountName)
    {
        _context.ChangeTracker.Clear();

        var asset = await _context.Assets
            .Include(x => x.Coin)
            .Include(x => x.Account)
            .Where(x => x.Coin.Name == coinName && x.Account.Name == accountName)
            .SingleAsync();

        return asset;
    }



}