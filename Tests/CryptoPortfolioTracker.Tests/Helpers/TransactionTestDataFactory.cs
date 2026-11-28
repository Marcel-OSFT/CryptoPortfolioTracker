using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CryptoPortfolioTracker.Configuration;
using CryptoPortfolioTracker.Enums;
using CryptoPortfolioTracker.Infrastructure;
using CryptoPortfolioTracker.Models;
using CryptoPortfolioTracker.Services;
using LanguageExt.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Assert = Xunit.Assert;

namespace CryptoPortfolioTracker.Tests.Helpers;

public sealed class TransactionTestDataFactory
{
    public async Task<PortfolioContext> CreateContextAsync(string databaseName = "CPT")
    {
        var options = new DbContextOptionsBuilder<PortfolioContext>()
            .UseInMemoryDatabase($"{databaseName}-{Guid.NewGuid()}")
            .Options;

        var context = new PortfolioContext(options);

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

        await context.SaveChangesAsync();

        return context;
    }

    public static async Task SeedAssetAsync(PortfolioContext context, TransactionService service, string coinNameFrom, string accountNameFrom, double quantity, double averageCostPrice)
    {
        var asset = context.Assets.FirstOrDefault(x => x.Coin.Name == coinNameFrom && x.Account.Name == accountNameFrom);

        Assert.True(asset != null);

        asset.Qty = quantity;
        asset.AverageCostPrice = averageCostPrice;
        context.Assets.Update(asset);
        await context.SaveChangesAsync();

        return;
    }

    public static async Task AddAccountAsync(PortfolioContext context, TransactionService service, string accountName)
    {
        var account = context.Accounts.FirstOrDefault(x => x.Name == accountName);

        if (account == null)
        {
            context.Accounts.Add(new Account(accountName));
            await context.SaveChangesAsync();
        }

        return;
    }

    public static async Task<Result<int>> AddBuySellOrConvertAsync(PortfolioContext context, TransactionService service, TransactionKind transactionKind, string coinNameFrom, string accountNameFrom, double quantityFrom, double priceFrom, 
                                                                        string coinNameTo, string accountNameTo, double quantityTo, double priceTo, string coinNameFee = "", double feeQty = 0.0)
    {
        Assert.True(transactionKind == TransactionKind.Buy || transactionKind == TransactionKind.Sell || transactionKind == TransactionKind.Convert);

        var _assetFrom = context.Assets
            .Include(x => x.Coin)
            .Include(x => x.Account)
            .FirstOrDefault(x => x.Coin.Name == coinNameFrom && x.Account.Name == accountNameFrom);
        
        Assert.True(_assetFrom != null);


        var _assetTo = context.Assets
            .Include(x => x.Coin)
            .Include(x => x.Account)
            .FirstOrDefault(x => x.Coin.Name == coinNameTo && x.Account.Name == accountNameTo);

        if (_assetTo == null)
        {
            var account = await context.Accounts.SingleAsync(x => x.Name == accountNameTo);
            var coin = await context.Coins.SingleAsync(x => x.Name == coinNameTo);

            _assetTo = AssetBuilder.Create()
                .WithAccount(account)
                .WithCoin(coin)
                .Build();
        }

        var _assetFee = feeQty > 0 
            ? context.Assets
                .Include(x => x.Coin)
                .Include(x => x.Account)
                .FirstOrDefault(x => x.Coin.Name == coinNameFee && x.Account.Name == accountNameFrom)
            : null;

        var hasFee = _assetFee != null && feeQty > 0;
        Assert.True((_assetFee != null && feeQty > 0) || (feeQty <= 0 && _assetFee == null));


        Mutation mutationOut;
        Mutation mutationIn;
        
    
        if (accountNameFrom == accountNameTo)
        {
            // then we have TWO BUY mutations. One OUT and one IN
            mutationOut = await CreateMutation(context, transactionKind, MutationDirection.Out, _assetFrom, quantityFrom, priceFrom);
            mutationIn = await CreateMutation(context, transactionKind, MutationDirection.In, _assetTo, quantityTo, priceTo);
        }
        else // then we have ONE BUY (OUT) and ONE TRANSFER (IN) mutation
        {
            mutationOut = await CreateMutation(context, transactionKind, MutationDirection.Out, _assetFrom, quantityFrom, priceFrom);
            mutationIn = await CreateMutation(context, TransactionKind.Transfer, MutationDirection.In, _assetTo, quantityTo, priceTo);
        }

        Mutation mutationFee = feeQty > 0 ? await CreateMutation(context, TransactionKind.Fee, MutationDirection.Out, _assetFee, feeQty, 0.0) : null;

        List<Mutation> mutations = new();

        mutations.Add(mutationOut);
        mutations.Add(mutationIn);
        if (mutationFee != null)
        {
            mutations.Add(mutationFee);
        }

        var transaction = new Transaction
        {
            TimeStamp = DateTime.UtcNow,
            Mutations = mutations
        };

        var result = await service.AddTransaction(transaction);

        return result ;
    }
    public static async Task<Result<int>> AddTransferAsync(PortfolioContext context, TransactionService service, string coinName, string accountNameFrom, string accountNameTo, double quantity, double price, string coinNameFee = "", double feeQty = 0.0)
    {
        Assert.True(accountNameFrom != accountNameTo);

        var _assetFrom = context.Assets
            .Include(x => x.Coin)
            .Include(x => x.Account)
            .FirstOrDefault(x => x.Coin.Name == coinName && x.Account.Name == accountNameFrom);

        Assert.True(_assetFrom != null);

        var _assetTo = context.Assets
            .Include(x => x.Coin)
            .Include(x => x.Account)
            .FirstOrDefault(x => x.Coin.Name == coinName && x.Account.Name == accountNameTo);

        if (_assetTo == null)
        {
            var account = await context.Accounts.SingleAsync(x => x.Name == accountNameTo);
            var coin = await context.Coins.SingleAsync(x => x.Name == coinName);

            _assetTo = AssetBuilder.Create()
                .WithAccount(account)
                .WithCoin(coin)
                .Build();
        }

        var _assetFee = feeQty > 0
           ? context.Assets
               .Include(x => x.Coin)
               .Include(x => x.Account)
               .FirstOrDefault(x => x.Coin.Name == coinNameFee && x.Account.Name == accountNameFrom)
           : null;

        var hasFee = _assetFee != null && feeQty > 0;
        Assert.True((_assetFee != null && feeQty > 0) || (feeQty <= 0 && _assetFee == null));

        Mutation mutationOut;
        Mutation mutationIn;

        // then we have TWO BUY mutations. One OUT and one IN
        mutationOut = await CreateMutation(context, TransactionKind.Transfer, MutationDirection.Out, _assetFrom, quantity, price);
        mutationIn = await CreateMutation(context, TransactionKind.Transfer, MutationDirection.In, _assetTo, quantity, price);
        
        Mutation mutationFee = feeQty > 0 ? await CreateMutation(context, TransactionKind.Fee, MutationDirection.Out, _assetFee, feeQty, 0.0) : null;

        List<Mutation> mutations = new();

        mutations.Add(mutationOut);
        mutations.Add(mutationIn);
        if (mutationFee != null)
        {
            mutations.Add(mutationFee);
        }

        var transaction = new Transaction
        {
            TimeStamp = DateTime.UtcNow,
            Mutations = mutations
        };

        var result = await service.AddTransaction(transaction);

        return result;
    }


    public static async Task<Result<int>> AddDepositOrWithdrawAsync(PortfolioContext context, TransactionService service, TransactionKind transactionKind, string coinName, string accountName, double quantity, double price)
    {
        Assert.True(transactionKind == TransactionKind.Deposit || transactionKind == TransactionKind.Withdraw);

        var asset = context.Assets
            .Include(x => x.Coin)
            .Include(x => x.Account)
            .FirstOrDefault(x => x.Coin.Name == coinName && x.Account.Name == accountName);

        if (asset == null)
        {
            var account = await context.Accounts.SingleAsync(x => x.Name == accountName);
            var coin = await context.Coins.SingleAsync(x => x.Name == coinName);
            
            asset = AssetBuilder.Create()
                .WithAccount(account)
                .WithCoin(coin)
                .Build();
        }

        var mutation = await CreateMutation(context, transactionKind, transactionKind == TransactionKind.Deposit ? MutationDirection.In : MutationDirection.Out, asset, quantity, price);

        var transaction = new Transaction
        {
            TimeStamp = DateTime.UtcNow,
            Mutations = new[] { mutation }
        };

        var result = await service.AddTransaction(transaction);

        return result;
    }


    public static Transaction CreateMutationTransaction(PortfolioContext context, TransactionKind type, MutationDirection direction, double quantity, double price)
    {
        var coin = context.Coins.Single();
        var account = context.Accounts.Single();

        var mutation = MutationBuilder.Create()
            .OfType(type)
            .QtyOf(quantity)
            .PriceOf(price)
            .Direction(direction)
            .WithAsset(asset => asset
                .WithCoin(coin)
                .WithAccount(account))
            .Build();

        return new Transaction
        {
            TimeStamp = DateTime.UtcNow,
            Mutations = new[] { mutation }
        };
    }


    //private static async Task<Mutation> CreateMutation(PortfolioContext context, TransactionKind type, MutationDirection direction, Coin coin, Account account, double quantity, double price)
    //{
    //    var asset = await context.Assets.SingleOrDefaultAsync(x => x.Coin == coin && x.Account == account);

    //    //*** asset does not exist, so set id to 0
    //    var assetId = asset != null ? asset.Id : 0;

    //    return MutationBuilder.Create()
    //        .OfType(type)
    //        .QtyOf(quantity)
    //        .PriceOf(price)
    //        .Direction(direction)
    //        .WithAsset(a => a
    //            .WithId(assetId)
    //            .WithCoin(coin)
    //            .WithAccount(account))
    //        .Build();
    //}


    private static async Task<Mutation> CreateMutation(PortfolioContext context, TransactionKind type, MutationDirection direction, Asset asset, double quantity, double price)
    {
        asset ??= new();
        
        var mutation = MutationBuilder.Create()
            .OfType(type)
            .QtyOf(quantity)
            .PriceOf(price)
            .Direction(direction)
            .Build();
        mutation.Asset = asset;

        return mutation;
    }


}
