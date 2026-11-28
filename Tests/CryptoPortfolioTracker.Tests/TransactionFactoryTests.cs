using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CryptoPortfolioTracker.Enums;
using CryptoPortfolioTracker.Models;
using CryptoPortfolioTracker.Services;
using CryptoPortfolioTracker.Tests.Helpers;
using LanguageExt.Common;
using Moq;

namespace CryptoPortfolioTracker.Tests;

public class TransactionFactoryTests
{
    //*** These tests are checking the processing logic of the TransactionDialog fields into a Transaction with its mutations.

    public TransactionFactoryTests()
    {

    }

    [Fact]
    public async Task WrapUpAsync_Deposit_ShouldBuildTransactionWithOneInMutation()
    {
        var bitcoin = TransactionFactoryHelper.CreateCoin(1, "Bitcoin", "BTC");
        var account = TransactionFactoryHelper.CreateAccount(10, "Main Account");

        var service = TransactionFactoryHelper.CreateService();

        service
            .Setup(x => x.GetCoinBySymbol("Bitcoin", "BTC"))
            .ReturnsAsync(new Result<Coin>(bitcoin));

        service
            .Setup(x => x.GetAccountByName("Main Account"))
            .ReturnsAsync(new Result<Account>(account));

        service
            .Setup(x => x.GetAssetIdByCoinAndAccount(bitcoin, account))
            .ReturnsAsync(new Result<int>(25));

        var details = new TransactionDetails
        {
            TransactionType = TransactionKind.Deposit,
            CoinASymbol = "BTC",
            CoinAName = "Bitcoin",
            AccountFrom = "Main Account",
            QtyA = 0.25,
            PriceA = 50_000
        };

        var timestamp = new DateTimeOffset(2026, 11, 18, 10, 30, 0, TimeSpan.FromHours(1));

        var factory = new TransactionFactory(service.Object);

        var transaction = await factory.WrapUpAsync(details, timestamp, "Monthly Bitcoin deposit", requestedAsset: new Asset(), id: 0);

        Assert.Equal(timestamp.DateTime, transaction.TimeStamp);
        Assert.Equal("Monthly Bitcoin deposit", transaction.Note);
        Assert.Equal(0, transaction.Id);
        Assert.Equal(TransactionKind.Deposit, transaction.Details.TransactionType);

        Assert.Single(transaction.Mutations);

        var mutation = transaction.Mutations.Single();

        Assert.Equal(TransactionKind.Deposit, mutation.Type);
        Assert.Equal(MutationDirection.In, mutation.Direction);
        Assert.Equal(0.25, mutation.Qty);
        Assert.Equal(50_000, mutation.Price);

        Assert.Equal(25, mutation.Asset.Id);
        Assert.Equal("BTC", mutation.Asset.Coin.Symbol);
        Assert.Equal("Bitcoin", mutation.Asset.Coin.Name);
        Assert.Equal("Main Account", mutation.Asset.Account.Name);
    }

    [Fact]
    public async Task WrapUpAsync_Withdraw_ShouldBuildOneOutMutation()
    {
        var bitcoin = TransactionFactoryHelper.CreateCoin(1, "Bitcoin", "BTC");
        var account = TransactionFactoryHelper.CreateAccount(10, "Main Account");

        var service = TransactionFactoryHelper.CreateService();

        service.Setup(x => x.GetCoinBySymbol("Bitcoin", "BTC"))
            .ReturnsAsync(new Result<Coin>(bitcoin));

        service.Setup(x => x.GetAccountByName("Main Account"))
            .ReturnsAsync(new Result<Account>(account));

        service.Setup(x => x.GetAssetIdByCoinAndAccount(bitcoin, account))
            .ReturnsAsync(new Result<int>(25));

        var details = TransactionFactoryHelper.CreateDetails(TransactionKind.Withdraw, "BTC", "Bitcoin", qtyA: 0.5, priceA: 50_000, accountFrom: "Main Account", accountTo: "Main Account");

        var transaction = await new TransactionFactory(service.Object).WrapUpAsync(details, DateTimeOffset.UtcNow, "Bitcoin withdrawal", requestedAsset: null, id: 0);

        var mutation = Assert.Single(transaction.Mutations);

        Assert.Equal(TransactionKind.Withdraw, mutation.Type);
        Assert.Equal(MutationDirection.Out, mutation.Direction);
        Assert.Equal(0.5, mutation.Qty);
        Assert.Equal(50_000, mutation.Price);
        Assert.Equal("BTC", mutation.Asset.Coin.Symbol);
        Assert.Equal("Main Account", mutation.Asset.Account.Name);
        Assert.Equal(25, mutation.Asset.Id);
    }

    [Fact]
    public async Task WrapUpAsync_Transfer_ShouldBuildTwoSameCoinMutations()
    {
        var bitcoin = TransactionFactoryHelper.CreateCoin(1, "Bitcoin", "BTC");
        var source = TransactionFactoryHelper.CreateAccount(10, "Account A");
        var destination = TransactionFactoryHelper.CreateAccount(11, "Account B");

        var service = TransactionFactoryHelper.CreateService();

        service.Setup(x => x.GetCoinBySymbol("Bitcoin", "BTC"))
            .ReturnsAsync(new Result<Coin>(bitcoin));

        service.Setup(x => x.GetAccountByName("Account A"))
            .ReturnsAsync(new Result<Account>(source));

        service.Setup(x => x.GetAccountByName("Account B"))
            .ReturnsAsync(new Result<Account>(destination));

        service.Setup(x => x.GetAssetIdByCoinAndAccount(It.Is<Coin>(c => c.Id == 1), It.Is<Account>(a => a.Id == 10)))
            .ReturnsAsync(new Result<int>(25));

        service.Setup(x => x.GetAssetIdByCoinAndAccount(It.Is<Coin>(c => c.Id == 1), It.Is<Account>(a => a.Id == 11)))
            .ReturnsAsync(new Result<int>(26));

        var details = TransactionFactoryHelper.CreateDetails(TransactionKind.Transfer, "BTC", "Bitcoin", qtyA: 0.5, priceA: 50_000, accountFrom: "Account A", accountTo: "Account B");

        var transaction = await new TransactionFactory(service.Object).WrapUpAsync(details, DateTimeOffset.UtcNow, "Bitcoin transfer", requestedAsset: null, id: 0);

        Assert.Equal(2, transaction.Mutations.Count);

        Assert.All(transaction.Mutations, mutation => Assert.Equal(TransactionKind.Transfer, mutation.Type));

        Assert.Contains(transaction.Mutations, mutation => mutation.Direction == MutationDirection.Out && mutation.Asset.Id == 25);

        Assert.Contains(transaction.Mutations, mutation => mutation.Direction == MutationDirection.In && mutation.Asset.Id == 26);
    }

    [Theory]
    [InlineData(TransactionKind.Convert, "BTC", "Bitcoin", "ETH", "Ethereum", 0.5, 50_000, 10, 2_500)]
    [InlineData(TransactionKind.Buy, "USDT", "Tether", "BTC", "Bitcoin", 50_000, 1, 1, 50_000)]
    [InlineData(TransactionKind.Sell, "BTC", "Bitcoin", "USDT", "Tether", 1, 50_000, 50_000, 1)]
    public async Task WrapUpAsync_TwoAssetTransaction_ShouldBuildOutAndInMutations(TransactionKind type, string coinASymbol, string coinAName, string coinBSymbol, string coinBName,
                                                                                        double qtyA, double priceA, double qtyB, double priceB)
    {
        var coinA = TransactionFactoryHelper.CreateCoin(1, coinAName, coinASymbol);
        var coinB = TransactionFactoryHelper.CreateCoin(2, coinBName, coinBSymbol);
        var account = TransactionFactoryHelper.CreateAccount(10, "Main Account");

        var service = TransactionFactoryHelper.CreateService();

        service.Setup(x => x.GetCoinBySymbol(coinAName, coinASymbol))
            .ReturnsAsync(new Result<Coin>(coinA));

        service.Setup(x => x.GetCoinBySymbol(coinBName, coinBSymbol))
            .ReturnsAsync(new Result<Coin>(coinB));

        service.Setup(x => x.GetAccountByName("Main Account"))
            .ReturnsAsync(new Result<Account>(account));

        service.Setup(x => x.GetAssetIdByCoinAndAccount(coinA, account))
            .ReturnsAsync(new Result<int>(25));

        service.Setup(x => x.GetAssetIdByCoinAndAccount(coinB, account))
            .ReturnsAsync(new Result<int>(26));

        var details = TransactionFactoryHelper.CreateDetails(type, coinASymbol, coinAName, qtyA, priceA, accountFrom: "Main Account", accountTo: "Main Account",
                                                                coinBSymbol: coinBSymbol, coinBName: coinBName, qtyB: qtyB, priceB: priceB);

        var transaction = await new TransactionFactory(service.Object).WrapUpAsync(details, DateTimeOffset.UtcNow, "Two-asset transaction", requestedAsset: null, id: 0);

        Assert.Equal(2, transaction.Mutations.Count);

        Assert.Contains(transaction.Mutations,
            mutation =>
                mutation.Direction == MutationDirection.Out &&
                mutation.Asset.Coin.Symbol == coinASymbol &&
                mutation.Qty == qtyA &&
                mutation.Price == priceA);

        Assert.Contains(transaction.Mutations,
            mutation =>
                mutation.Direction == MutationDirection.In &&
                mutation.Asset.Coin.Symbol == coinBSymbol &&
                mutation.Qty == qtyB &&
                mutation.Price == priceB);
    }

    [Theory]
    [InlineData(TransactionKind.Convert)]
    [InlineData(TransactionKind.Buy)]
    [InlineData(TransactionKind.Sell)]
    public async Task WrapUpAsync_CombinedTransfer_ShouldUseTransactionKindForOut(TransactionKind kind)
    {
        var tether = TransactionFactoryHelper.CreateCoin(1, "Tether", "USDT");
        var bitcoin = TransactionFactoryHelper.CreateCoin(2, "Bitcoin", "BTC");
        var accountA = TransactionFactoryHelper.CreateAccount(10, "Account A");
        var accountB = TransactionFactoryHelper.CreateAccount(11, "Account B");

        var service = TransactionFactoryHelper.CreateService();

        service.Setup(x => x.GetCoinBySymbol("Tether", "USDT"))
            .ReturnsAsync(new Result<Coin>(tether));

        service.Setup(x => x.GetCoinBySymbol("Bitcoin", "BTC"))
            .ReturnsAsync(new Result<Coin>(bitcoin));

        service.Setup(x => x.GetAccountByName("Account A"))
            .ReturnsAsync(new Result<Account>(accountA));

        service.Setup(x => x.GetAccountByName("Account B"))
            .ReturnsAsync(new Result<Account>(accountB));

        service.Setup(x => x.GetAssetIdByCoinAndAccount(tether, accountA))
            .ReturnsAsync(new Result<int>(25));

        service.Setup(x => x.GetAssetIdByCoinAndAccount(bitcoin, accountB))
            .ReturnsAsync(new Result<int>(26));

        var details = TransactionFactoryHelper.CreateDetails(kind, "USDT", "Tether", qtyA: 50_000, priceA: 1, accountFrom: "Account A", accountTo: "Account B",
                                                                coinBSymbol: "BTC",  coinBName: "Bitcoin", qtyB: 1,  priceB: 50_000);

        var transaction = await new TransactionFactory(service.Object).WrapUpAsync(details, DateTimeOffset.UtcNow, "Buy Bitcoin and transfer it", requestedAsset: null, id: 0);

        Assert.Equal(2, transaction.Mutations.Count);

        var tetherOut = Assert.Single(transaction.Mutations, mutation => mutation.Direction == MutationDirection.Out);

        Assert.Equal(kind, tetherOut.Type);
        Assert.Equal("USDT", tetherOut.Asset.Coin.Symbol);
        Assert.Equal("Account A", tetherOut.Asset.Account.Name);
        Assert.Equal(50_000, tetherOut.Qty);
        Assert.Equal(1, tetherOut.Price);

        var bitcoinIn = Assert.Single(transaction.Mutations, mutation => mutation.Direction == MutationDirection.In);

        Assert.Equal(TransactionKind.Transfer, bitcoinIn.Type);
        Assert.Equal("BTC", bitcoinIn.Asset.Coin.Symbol);
        Assert.Equal("Account B", bitcoinIn.Asset.Account.Name);
        Assert.Equal(1, bitcoinIn.Qty);
        Assert.Equal(50_000, bitcoinIn.Price);
    }

    [Theory]
    [InlineData(TransactionKind.Convert)]
    [InlineData(TransactionKind.Buy)]
    [InlineData(TransactionKind.Sell)]
    public async Task WrapUpAsync_TwoAssetWithFee_ShouldBuildThreeMutations(TransactionKind type)
    {
        var coinA = TransactionFactoryHelper.CreateCoin(1, "Bitcoin", "BTC");
        var coinB = TransactionFactoryHelper.CreateCoin(2, "Ethereum", "ETH");
        var feeCoin = TransactionFactoryHelper.CreateCoin(3, "Tether", "USDT");
        var account = TransactionFactoryHelper.CreateAccount(10, "Main Account");

        var service = TransactionFactoryHelper.CreateService();

        service.Setup(x => x.GetCoinBySymbol("Bitcoin", "BTC"))
            .ReturnsAsync(new Result<Coin>(coinA));
        service.Setup(x => x.GetCoinBySymbol("Ethereum", "ETH"))
            .ReturnsAsync(new Result<Coin>(coinB));
        service.Setup(x => x.GetCoinBySymbol("Tether", "USDT"))
            .ReturnsAsync(new Result<Coin>(feeCoin));
        service.Setup(x => x.GetAccountByName("Main Account"))
            .ReturnsAsync(new Result<Account>(account));

        service.Setup(x => x.GetAssetIdByCoinAndAccount(coinA, account))
            .ReturnsAsync(new Result<int>(25));
        service.Setup(x => x.GetAssetIdByCoinAndAccount(coinB, account))
            .ReturnsAsync(new Result<int>(26));
        service.Setup(x => x.GetAssetIdByCoinAndAccount(feeCoin, account))
            .ReturnsAsync(new Result<int>(27));

        var details = TransactionFactoryHelper.CreateDetails(
            type,
            coinASymbol: "BTC",
            coinAName: "Bitcoin",
            qtyA: 0.5,
            priceA: 50_000,
            accountFrom: "Main Account",
            accountTo: "Main Account",
            coinBSymbol: "ETH",
            coinBName: "Ethereum",
            qtyB: 10,
            priceB: 2_500,
            feeCoinSymbol: "USDT",
            feeCoinName: "Tether",
            feeQty: 25);

        var transaction = await new TransactionFactory(service.Object).WrapUpAsync(details, DateTimeOffset.UtcNow, "Two-asset transaction with fee", requestedAsset: null, id: 0);

        Assert.Equal(3, transaction.Mutations.Count);

        var outMutation = Assert.Single(transaction.Mutations, x => x.Direction == MutationDirection.Out && x.Asset.Coin.Symbol == "BTC");

        var inMutation = Assert.Single(transaction.Mutations, x => x.Direction == MutationDirection.In && x.Asset.Coin.Symbol == "ETH");

        var feeMutation = Assert.Single(transaction.Mutations, x => x.Type == TransactionKind.Fee);

        Assert.Equal(type, outMutation.Type);
        Assert.Equal(type, inMutation.Type);
        Assert.Equal(0.5, outMutation.Qty);
        Assert.Equal(10, inMutation.Qty);
        Assert.Equal(25, feeMutation.Qty);
        Assert.Equal(TransactionKind.Fee, feeMutation.Type);
        Assert.Equal(MutationDirection.Out, feeMutation.Direction);
    }

    [Theory]
    [InlineData(TransactionKind.Convert)]
    [InlineData(TransactionKind.Buy)]
    [InlineData(TransactionKind.Sell)]
    public async Task WrapUpAsync_CombinedTransferWithFee_ShouldBuildThreeMutations(TransactionKind kind)
    {
        var tether = TransactionFactoryHelper.CreateCoin(1, "Tether", "USDT");
        var bitcoin = TransactionFactoryHelper.CreateCoin(2, "Bitcoin", "BTC");
        var accountA = TransactionFactoryHelper.CreateAccount(10, "Account A");
        var accountB = TransactionFactoryHelper.CreateAccount(11, "Account B");

        var service = TransactionFactoryHelper.CreateService();

        service.Setup(x => x.GetCoinBySymbol("Tether", "USDT"))
            .ReturnsAsync(new Result<Coin>(tether));

        service.Setup(x => x.GetCoinBySymbol("Bitcoin", "BTC"))
            .ReturnsAsync(new Result<Coin>(bitcoin));

        service.Setup(x => x.GetAccountByName("Account A"))
            .ReturnsAsync(new Result<Account>(accountA));

        service.Setup(x => x.GetAccountByName("Account B"))
            .ReturnsAsync(new Result<Account>(accountB));

        service.Setup(x => x.GetAssetIdByCoinAndAccount(tether, accountA))
            .ReturnsAsync(new Result<int>(25));

        service.Setup(x => x.GetAssetIdByCoinAndAccount(bitcoin, accountB))
            .ReturnsAsync(new Result<int>(26));

        var details = TransactionFactoryHelper.CreateDetails(kind, "USDT", "Tether", qtyA: 50_000, priceA: 1, accountFrom: "Account A", accountTo: "Account B",
                                                                coinBSymbol: "BTC", coinBName: "Bitcoin", qtyB: 1, priceB: 50_000, feeCoinSymbol: "USDT", feeCoinName: "Tether", feeQty: 25);

        var transaction = await new TransactionFactory(service.Object).WrapUpAsync(details, DateTimeOffset.UtcNow, "Buy Bitcoin and transfer it and pay fee", requestedAsset: null, id: 0);

        Assert.Equal(3, transaction.Mutations.Count);

        var tetherOut = transaction.Mutations.Where(x => x.Direction == MutationDirection.Out).OrderBy(x => x.Type).ToList();

        Assert.Equal(2, tetherOut.Count);

        Assert.Equal(kind, tetherOut[0].Type);
        Assert.Equal("USDT", tetherOut[0].Asset.Coin.Symbol);
        Assert.Equal("Account A", tetherOut[0].Asset.Account.Name);
        Assert.Equal(50_000, tetherOut[0].Qty);
        Assert.Equal(1, tetherOut[0].Price);
        // Fee portion
        Assert.Equal(TransactionKind.Fee, tetherOut[1].Type);
        Assert.Equal("USDT", tetherOut[1].Asset.Coin.Symbol);
        Assert.Equal("Account A", tetherOut[1].Asset.Account.Name);
        Assert.Equal(25, tetherOut[1].Qty);
        Assert.Equal(0, tetherOut[1].Price);

        var bitcoinIn = Assert.Single(transaction.Mutations, mutation => mutation.Direction == MutationDirection.In);

        Assert.Equal(TransactionKind.Transfer, bitcoinIn.Type);
        Assert.Equal("BTC", bitcoinIn.Asset.Coin.Symbol);
        Assert.Equal("Account B", bitcoinIn.Asset.Account.Name);
        Assert.Equal(1, bitcoinIn.Qty);
        Assert.Equal(50_000, bitcoinIn.Price);
    }




    [Fact]
    public async Task WrapUpAsync_TransferWithFee_ShouldBuildThreeMutations()
    {
        var bitcoin = TransactionFactoryHelper.CreateCoin(1, "Bitcoin", "BTC");
        var feeCoin = TransactionFactoryHelper.CreateCoin(2, "Tether", "USDT");
        var accountA = TransactionFactoryHelper.CreateAccount(10, "Account A");
        var accountB = TransactionFactoryHelper.CreateAccount(11, "Account B");

        var service = TransactionFactoryHelper.CreateService();

        service.Setup(x => x.GetCoinBySymbol("Bitcoin", "BTC"))
            .ReturnsAsync(new Result<Coin>(bitcoin));
        service.Setup(x => x.GetCoinBySymbol("Tether", "USDT"))
            .ReturnsAsync(new Result<Coin>(feeCoin));
        service.Setup(x => x.GetAccountByName("Account A"))
            .ReturnsAsync(new Result<Account>(accountA));
        service.Setup(x => x.GetAccountByName("Account B"))
            .ReturnsAsync(new Result<Account>(accountB));

        service.Setup(x => x.GetAssetIdByCoinAndAccount(bitcoin, accountA))
            .ReturnsAsync(new Result<int>(25));

        service.Setup(x => x.GetAssetIdByCoinAndAccount(bitcoin, accountB))
            .ReturnsAsync(new Result<int>(26));

        service.Setup(x => x.GetAssetIdByCoinAndAccount(feeCoin, accountA))
            .ReturnsAsync(new Result<int>(27));

        var details = TransactionFactoryHelper.CreateDetails(
            TransactionKind.Transfer,
            coinASymbol: "BTC",
            coinAName: "Bitcoin",
            qtyA: 0.5,
            priceA: 50_000,
            accountFrom: "Account A",
            accountTo: "Account B",
            feeCoinSymbol: "USDT",
            feeCoinName: "Tether",
            feeQty: 25);

        var transaction = await new TransactionFactory(service.Object).WrapUpAsync(details, DateTimeOffset.UtcNow, "Bitcoin transfer with fee", requestedAsset: null,
                id: 0);

        Assert.Equal(3, transaction.Mutations.Count);

        var outMutation = Assert.Single(transaction.Mutations, x => x.Direction == MutationDirection.Out && x.Asset.Coin.Symbol == "BTC");

        var inMutation = Assert.Single(transaction.Mutations, x => x.Direction == MutationDirection.In &&  x.Asset.Coin.Symbol == "BTC");

        var feeMutation = Assert.Single(transaction.Mutations, x => x.Type == TransactionKind.Fee);

        Assert.Equal(TransactionKind.Transfer, outMutation.Type);
        Assert.Equal(TransactionKind.Transfer, inMutation.Type);
        Assert.Equal("Account A", outMutation.Asset.Account.Name);
        Assert.Equal("Account B", inMutation.Asset.Account.Name);
        Assert.Equal(25, feeMutation.Qty);
    }

}
