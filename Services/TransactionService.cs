using ABI.Microsoft.UI.Xaml;
using CommunityToolkit.Mvvm.ComponentModel;
using CryptoPortfolioTracker.Enums;
using CryptoPortfolioTracker.Helpers;
using CryptoPortfolioTracker.Infrastructure;
using CryptoPortfolioTracker.Models;
using LanguageExt;
using LanguageExt.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.UI;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data.Entity.Infrastructure;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace CryptoPortfolioTracker.Services;


public interface ITransactionLookupService
{
    Task<Result<Coin>> GetCoinBySymbol(string coinName, string coinSymbol);
    Task<Result<Account>> GetAccountByName(string name);
    Task<Result<int>> GetAssetIdByCoinAndAccount(Coin coin, Account account);
}


public interface ITransactionService : ITransactionLookupService
{
    ObservableCollection<Transaction>? ListAssetTransactions { get; }

    public Task<Result<List<string>>> GetCoinSymbolsFromLibrary();
    public Task<Result<Coin>> GetCoinBySymbol(string coinName, string coinSymbol);
    public Task<Result<List<string>>> GetCoinSymbolsExcludingStablecoinsFromLibraryExcluding(string symbolName);
    public Task<Result<List<string>>> GetCoinSymbolsFromAssets();
    public Task<Result<List<string>>> GetCoinSymbolsExcludingStablecoinsFromLibrary();
    public Task<Result<List<string>>> GetCoinSymbolsExcludingStablecoinsFromAssets();
    public Task<Result<Account>> GetAccountByName(string name);
    public Task<Result<int>> GetAssetIdByCoinAndAccount(Coin coin, Account account);
    public Task<Result<List<string>>> GetAccountNames(string? symbolName, bool needLiquidity);
    public Task<Result<List<string>>> GetAccountNamesExcluding(string excludedAccountName);
    public Task<Result<List<string>>> GetStablecoinsFromAssets();
    public Task<Result<List<string>>> GetStablecoinsFromLibrary();
    public Task<Result<double[]>> GetPrice(string symbolName, string accountName);
    public Task<Result<double>> GetPriceFromLibrary(string symbolName);
    public Task<Result<int>> AddTransaction(Transaction transaction);
    public Task<Result<int>> DeleteTransaction(Transaction transactionToDelete);
    public Task<Result<int>> EditTransaction(Transaction transactionNew, Transaction transactionOld);
    Task<ObservableCollection<Transaction>> UpdateListAssetTransactions(Transaction modifiedTransaction);
    Task<bool> RemoveFromListAssetTransactions(Transaction deletedTransaction);
    void ClearAssetTransactionsList();
    void ReloadValues();
    public Task<Result<List<string>>> GetStablecoinsFromLibraryExcluding(string symbolName);
    Task<Result<bool>> IsCoinStablecoin(string symbolName);
    Task<Result<double>> GetQuantity(string symbolName, string accountName);
    Task<Result<List<string>>> GetCoinSymbolsWithBalanceByAccount(string accountName);
    Task<List<Transaction>> GetTransactionsByCoin(int coinId);
    Task<List<Transaction>> GetTransactionsByAsset(int assetId);
}

public partial class TransactionService :  ObservableObject, ITransactionService
{
    private readonly IAppConstants _appConstants;
    private readonly IAppState _appState;
    private PortfolioContext Context => _appState.Context;
    public ObservableCollection<Transaction>? ListAssetTransactions { get; private set; } = [];

    public TransactionService(IAppState appState, IAppConstants appConstants)
    {
        _appConstants = appConstants;
        _appState = appState;
        _appState.ContextChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Context));
        };
    }

    //public async Task<ObservableCollection<Transaction>> PopulateTransactionsByAssetList(int assetId)
    //{
    //    var getResult = await GetTransactionsByAsset(assetId);
    //    ListAssetTransactions = getResult.Match(
    //        list => new ObservableCollection<Transaction>(list),
    //        err => []);
        
    //    return ListAssetTransactions;
    //}

    public void ClearAssetTransactionsList()
    {
        if (ListAssetTransactions is not null)
        {
            ListAssetTransactions = [];
        }
    }
    public async Task<ObservableCollection<Transaction>> UpdateListAssetTransactions(Transaction updatedTransaction)
    {
        ObservableCollection<Transaction> updated = [];

        if (ListAssetTransactions is null || !ListAssetTransactions.Any()) { return updated; }

        var transaction = ListAssetTransactions.Where(x => x.Id == updatedTransaction.Id).Single();
        var index = ListAssetTransactions.IndexOf(transaction);
        
        if (index >= 0)
        {
            updatedTransaction.ExtractDetailsFromMutations();
            ListAssetTransactions[index] = updatedTransaction;
            updated.Add(updatedTransaction);
        }
        return updated;
    }
    public Task<bool> RemoveFromListAssetTransactions(Transaction deletedTransaction)
    {
        if (ListAssetTransactions is null || !ListAssetTransactions.Any()) { return Task.FromResult(false); }
        var transactionToDelete = ListAssetTransactions.Where(x => x.Id == deletedTransaction.Id).Single();
        ListAssetTransactions.Remove(transactionToDelete);
        return Task.FromResult(true);
    }
    public async Task<Result<List<string>>> GetCoinSymbolsFromLibrary()
    {
        var context = Context;
        List<string> _result;
        try
        {
           _result = await context.Coins
                .AsNoTracking()
                .Select(x => x.Symbol.ToUpper() + " " + x.Name)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }

    public async Task<Result<Coin>> GetCoinBySymbol(string coinName, string coinSymbol)
    {
        var context = Context;
        Coin coin;
        
        try
        {
            coin = await context.Coins
                .AsNoTracking()
                .Where(x => x.Symbol.ToLower() == coinSymbol.ToLower() 
                    && x.Name.ToLower() == coinName.ToLower() )
                .Include(x => x.Narrative)
                .Include(x => x.PriceLevels)
                .SingleAsync();
        }
        catch (Exception ex)
        {
            return new Result<Coin>(ex);
        }
        return coin;
    }
    public async Task<Result<Account>> GetAccountByName(string name)
    {
        var context = Context;
        Account account;
        try
        {
            account = await context.Accounts
                .AsNoTracking()
                .Where(x => x.Name.ToLower() == name.ToLower())
                .SingleAsync();
        }
        catch (Exception ex)
        {
            return new Result<Account>(ex);
        }
        return account;
    }
    public async Task<Result<List<string>>> GetCoinSymbolsExcludingStablecoinsFromLibraryExcluding(string symbolName)
    {
        var context = Context;
        List<string> _result;
        var _symbol = symbolName.Split(' ',2);
        if (symbolName == null || symbolName == "") { return new List<string>(); }

        try
        {
            var _scNarrative = await context.Narratives
                .AsNoTracking()
                .Where(x => x.Name == "Stablecoin")
                .FirstOrDefaultAsync();

            _result = await context.Coins
                .AsNoTracking()
                .Where(x => 
                     !(x.Symbol.ToLower() == _symbol[0].ToLower() 
                     && x.Name.ToLower() == _symbol[1].ToLower())
                    && x.Narrative != _scNarrative)
                .Select(x => x.Symbol.ToUpper() + " " + x.Name)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }

    public async Task<Result<bool>> IsCoinStablecoin(string symbolName)
    {
        var context = Context;
        List<string> _query;
        bool isStablecoin = false;
        var _symbol = symbolName.Split(' ', 2);
        if (symbolName == null || symbolName == "") { return new Result<bool>(false); }

        try
        {
            var _scNarrative = await context.Narratives
                .AsNoTracking()
                .Where(x => x.Name == "Stablecoin")
                .FirstOrDefaultAsync();

            _query = await context.Coins
                .AsNoTracking()
                .Where(x => x.Symbol.ToLower() == _symbol[0].ToLower() && x.Narrative == _scNarrative)
                .Select(x => x.Symbol)
                .ToListAsync();

            if (_query != null && _query.Count > 0)
            {
                isStablecoin = true;
            }
        }
        catch (Exception ex)
        {
            return new Result<bool>(ex);
        }
        return new Result<bool>(isStablecoin);
    }


    public async Task<Result<List<string>>> GetStablecoinsFromLibraryExcluding(string symbolName)
    {
        var context = Context;
        List<string> _result;
        var _symbol = symbolName.Split(' ', 2);
        if (symbolName == null || symbolName == "") { return new List<string>(); }

        try
        {
            var _scNarrative = await context.Narratives
                .AsNoTracking()
                .Where(x => x.Name == "Stablecoin")
                .FirstOrDefaultAsync();

            _result = await context.Coins
                .AsNoTracking()
                .Where(x =>
                     !(x.Symbol.ToLower() == _symbol[0].ToLower()
                     && x.Name.ToLower() == _symbol[1].ToLower())
                    && x.Narrative == _scNarrative)
                .Select(x => x.Symbol.ToUpper() + " " + x.Name)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }

    public async Task<Result<int>> GetAssetIdByCoinAndAccount(Coin coin, Account account)
    {
        var context = Context;
        Asset? asset;
        try
        {
            asset = await context.Assets
                .AsNoTracking()
                .Where(x => x.Coin == coin && x.Account == account)
                .Include(x => x.Coin)
                .Include(y => y.Account)
                .SingleOrDefaultAsync();
        }
        catch (Exception ex)
        {
            return new Result<int>(ex);
        }
        return asset != null ? asset.Id : 0;
    }
    public async Task<Result<List<string>>> GetCoinSymbolsFromAssets()
    {
        var context = Context;
        List<string> _result;
        try
        {
            _result = await context.Assets
                .AsNoTracking()
                .Where(x => x.Qty > 0)
                .Include(x => x.Coin)
                .GroupBy(asset => asset.Coin)
                .Select(assetGroup => assetGroup.Key.Symbol.ToUpper() + " " + assetGroup.Key.Name)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }
    public async Task<Result<List<string>>> GetCoinSymbolsWithBalanceByAccount(string accountName)
    {
        var context = Context;
        List<string> _result;
        try
        {
            _result = await context.Assets
                .AsNoTracking()
                .Where(x =>  x.Account.Name == accountName)
                .Where(x => x.Qty > 0)
                .Select(c =>   c.Coin.Symbol.ToUpper() + " " + c.Coin.Name)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }

    public async Task<Result<List<string>>> GetCoinSymbolsExcludingStablecoinsFromAssets()
    {
        var context = Context;
        List<string> _result;
        try
        {
            var _scNarrative = await context.Narratives
                .AsNoTracking()
                .Where(x => x.Name == "Stablecoin")
                .FirstOrDefaultAsync();

            _result = await context.Assets
                .AsNoTracking()
                .Where(s => s.Coin.Narrative != _scNarrative && s.Qty > 0)
                .Include(x => x.Coin)
                .GroupBy(asset => asset.Coin)
                .Select(assetGroup => assetGroup.Key.Symbol.ToUpper() + " " + assetGroup.Key.Name)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }
    public async Task<Result<List<string>>> GetCoinSymbolsExcludingStablecoinsFromLibrary()
    {
        var context = Context;
        List<string> _result;
        try
        {
            var _scNarrative = await context.Narratives
                .AsNoTracking()
                .Where(x => x.Name == "Stablecoin")
                .FirstOrDefaultAsync();

            _result = await context.Coins
                .AsNoTracking()
                .Where(s => s.Narrative != _scNarrative)
                .Select(x => x.Symbol.ToUpper() + " " + x.Name)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }

    public async Task<Result<List<string>>> GetStablecoinsFromAssets()
    {
        var context = Context;
        List<string> _result;
        try
        {
            var _scNarrative = await context.Narratives
                .AsNoTracking()
                .Where(x => x.Name == "Stablecoin")
                .FirstOrDefaultAsync();

            _result = await context.Assets
                .AsNoTracking()
               .Where(s => s.Coin.Narrative == _scNarrative)
               .Include(x => x.Coin)
               .GroupBy(asset => asset.Coin)
               .Select(assetGroup => assetGroup.Key.Symbol.ToUpper() + " " + assetGroup.Key.Name)
               .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }
    public async Task<Result<List<string>>> GetStablecoinsFromLibrary()
    {
        var context = Context;
        List<string> _result;
        try
        {
            var _scNarrative = await context.Narratives
                .AsNoTracking()
                .Where(x => x.Name == "Stablecoin")
                .FirstOrDefaultAsync();

            _result = await context.Coins
                .AsNoTracking()
                .Where(x => x.Narrative == _scNarrative)
                .Select(x => x.Symbol.ToUpper() + " " + x.Name)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }
    public async Task<Result<double[]>> GetPrice(string symbolName, string accountName)
    {
        var context = Context;
        double[] _result;
        var _symbol = symbolName.Split(' ', 2);

        if (symbolName == null || symbolName == "" || accountName == null || accountName == "") { return new double[] { 0, 0 }; }

        try
        {
            _result = await context.Assets
                .AsNoTracking()
                .Where(x =>
                    x.Coin.Symbol.ToLower() == _symbol[0].ToLower()
                    && x.Coin.Name.ToLower() == _symbol[1].ToLower()
                    && x.Account.Name.ToLower() == accountName.ToLower())
                .Include(x => x.Coin)
                .Select(i => new double[] { i.Coin.Price, i.AverageCostPrice })
                .SingleAsync();
        }
        catch (Exception ex)
        {
            return new Result<double[]>(ex);
        }
        return _result ?? ([0, 0]);
    }

    public async Task<Result<double>> GetQuantity(string symbolName, string accountName)
    {
        var context = Context;
        double _result;
        var _symbol = symbolName.Split(' ', 2);

        if (symbolName == null || symbolName == "" || accountName == null || accountName == "") { return 0.0; }

        try
        {
            _result = await context.Assets
                .AsNoTracking()
                .Where(x =>
                    x.Coin.Symbol.ToLower() == _symbol[0].ToLower()
                    && x.Coin.Name.ToLower() == _symbol[1].ToLower()
                    && x.Account.Name.ToLower() == accountName.ToLower())
                .Select(i => i.Qty)
                .SingleAsync();
        }
        catch (Exception ex)
        {
            return new Result<double>(ex);
        }
        return _result;
    }



    public async Task<Result<double>> GetPriceFromLibrary(string symbolName)
    {
        var context = Context;
        double _result;
        var _symbol = symbolName.Split(' ', 2);

        if (symbolName == null || symbolName == "") { return 0; }
        try
        {
            _result = await context.Coins
                .AsNoTracking()
                .Where(x => 
                    x.Symbol.ToLower() == _symbol[0].ToLower()
                    && x.Name.ToLower() == _symbol[1].ToLower())
                .Select(i => i.Price)
                .SingleAsync();
        }
        catch (Exception ex)
        {
            return new Result<double>(ex);
        }
        return _result;
    }
    
   
    public async Task<Result<List<string>>> GetAccountNames(string? symbolName = null, bool needLiquidity = false)
    {
        var context = Context;
        List<string> _result;

        try
        {
            if (symbolName == null || symbolName == "")
            {
                _result = await context.Accounts.Select(x => x.Name).ToListAsync();
            }
            else
            {
                var _symbol = symbolName.Split(' ', 2);

                _result = await context.Assets
                    .AsNoTracking()
                    .Where(x =>
                        x.Coin.Symbol.ToLower() == _symbol[0].ToLower()
                        && x.Coin.Name.ToLower() == _symbol[1].ToLower()
                        && (!needLiquidity || x.Qty > 0))
                    .Select(x => x.Account.Name)
                    .ToListAsync();
            }
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }


    public async Task<Result<List<string>>> GetAccountNamesExcluding(string excludedAccountName)
    {
        var context = Context;
        List<string> _result;
        if (excludedAccountName == null || excludedAccountName == "")
        {
            return new List<string>();
        }

        try
        {
            _result = await context.Accounts
                .AsNoTracking()
                .Where(x => x.Name.ToLower() != excludedAccountName.ToLower())
                .Select(x => x.Name)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<string>>(ex);
        }
        return _result.OrderBy(x => x).ToList() ?? [];
    }
    
    public async Task<Result<int>> AddTransaction(Transaction transaction)
    {
        var validation = ValidateTransaction(transaction);
        if (!validation.IsSuccess)
        {
            return validation.Map(_ => 0);
        }

        var mutations = transaction.Mutations.OrderByDescending(x => x.Direction).OrderBy(y => y.Type);

        try
        {
            var context = Context;
            context.ChangeTracker?.Clear();
            foreach (var mutation in mutations)
            {
                //Check if ASSET (=combination CoinId and AccountId) already exists.
                //Asset? currentAsset = null;
                Asset? addedAsset = null;
                Asset? currentAsset = null;

                CheckForExistingAsset(context, mutation, addedAsset, ref currentAsset);

                if (currentAsset != null)
                {
                    mutation.Asset = RecalculateAsset(mutation, currentAsset)
                       .Match(
                            Succ: asset => asset, 
                            Fail: err => throw new Exception(err.Message, err));
                }
                else
                {
                    mutation.Asset = CreateNewAsset(context, mutation)
                       .Match(Succ: asset => asset, Fail: err => throw new Exception(err.Message, err));
                    // New Asset, so add this to the context
                    if (mutation.Asset is not null)
                    {
                        context.Assets.Add(mutation.Asset);

                        //add MarketCharts for this new Asset
                        var suffix = mutation.Asset.Coin.Name.Contains("_pre-listing") ? "-prelisting" : "";
                        //var fileName = AppConstants.ChartsFolder + "\\MarketChart_" + mutation.Asset.Coin.ApiId + suffix + ".json";
                        var fileName = Path.Combine(_appConstants.ChartsFolder, $"MarketChart_{mutation.Asset.Coin.ApiId}{suffix}.json");
                        if (!File.Exists(fileName))
                        {
                            await using FileStream createStream = File.Create(fileName);
                        }
                    }
                    addedAsset = mutation.Asset;
                }
            } //End of All mutations

            //******** Transaction transactionNew = new Transaction();
            var transactionNew = TransactionBuilder.Create()
                .WithMutations(transaction.Mutations)
                .ExecutedOn(transaction.TimeStamp)
                .WithNote(transaction.Note)
                .Build();

            context.Transactions.Add(transactionNew);
           // context.Transactions.Update(transactionNew);
            await context.SaveChangesAsync();
            context.ChangeTracker?.Clear();
            return transactionNew.Id;
        }
        catch (Exception ex)
        {
            RejectChanges();
            return new Result<int>(ex);
        }
    }

    private static void CheckForExistingAsset(PortfolioContext context, Mutation? mutation, Asset? addedAsset, ref Asset? currentAsset)
    {
        currentAsset = mutation.Asset is not null
                            ? context.Assets
                                //.AsNoTracking()
                                .Where(x => x.Coin.Symbol.ToLower() == mutation.Asset.Coin.Symbol.ToLower() && x.Account.Name.ToLower() == mutation.Asset.Account.Name.ToLower())
                                .Include(x => x.Coin)
                                .Include (x => x.Account)
                                .SingleOrDefault()
                                : null;

        if (currentAsset == null && addedAsset != null)
        {
            currentAsset = addedAsset;
            addedAsset = null;
        }
       
    }



    private static bool MutationsAreEqual(
    ICollection<Mutation> oldMutations,
    ICollection<Mutation> newMutations)
    {
        if (oldMutations is null
            || newMutations is null
            || oldMutations.Count != newMutations.Count)
        {
            return false;
        }

        var oldOrdered = oldMutations
            .OrderBy(x => x.Type)
            .ThenBy(x => x.Direction)
            .ThenBy(x => x.Asset.Coin.Id)
            .ThenBy(x => x.Asset.Account.Id)
            .ToList();

        var newOrdered = newMutations
            .OrderBy(x => x.Type)
            .ThenBy(x => x.Direction)
            .ThenBy(x => x.Asset.Coin.Id)
            .ThenBy(x => x.Asset.Account.Id)
            .ToList();

        for (var i = 0; i < oldOrdered.Count; i++)
        {
            var oldMutation = oldOrdered[i];
            var newMutation = newOrdered[i];

            if (oldMutation.Type != newMutation.Type
                || oldMutation.Direction != newMutation.Direction
                || oldMutation.Qty != newMutation.Qty
                || oldMutation.Price != newMutation.Price
                || oldMutation.Asset.Coin.Id != newMutation.Asset.Coin.Id
                || oldMutation.Asset.Account.Id != newMutation.Asset.Account.Id)
            {
                return false;
            }
        }

        return true;
    }

    private readonly record struct TransactionEditComparison(bool MutationsChanged, bool NoteChanged, bool TimeStampChanged)
    {
        public bool HasChanges => MutationsChanged || NoteChanged || TimeStampChanged;
    }

    private static TransactionEditComparison CompareTransactions(Transaction oldTransaction, Transaction newTransaction)
    {
        if (oldTransaction is null || newTransaction is null)
        {
            throw new ArgumentException("Old and new transactions are required.");
        }

        var mutationsChanged = !MutationsAreEqual(oldTransaction.Mutations, newTransaction.Mutations);

        return new TransactionEditComparison(
            MutationsChanged: mutationsChanged,
            NoteChanged: oldTransaction.Note != newTransaction.Note,
            TimeStampChanged: oldTransaction.TimeStamp != newTransaction.TimeStamp);
    }



    public async Task<Result<int>> EditTransaction(Transaction transactionNew, Transaction _transactionToEdit)
    {
        var context = Context;

        var validation = ValidateTransaction(transactionNew, _transactionToEdit);
        if (!validation.IsSuccess)
        {
            return validation.Map(_ => 0);
        }

        var comparison = CompareTransactions(_transactionToEdit, transactionNew);

        if (!comparison.HasChanges)
        {
            return _transactionToEdit.Id;
        }

        if (!comparison.MutationsChanged)
        {
            await UpdateTransactionMetadataAsync(transactionNew, _transactionToEdit, context);
            return _transactionToEdit.Id;
        }

        
        //*** Normal Edit flow -> proccess the modified mutations
        context.ChangeTracker?.Clear();
        var result = 0;
        if (_transactionToEdit == null || transactionNew == null)
        {
            return 0;
        }
        try
        {
            var transactionToEdit = await context.Transactions
                .Where(x => x.Id == _transactionToEdit.Id)
                .Include(x => x.Mutations)
                    .ThenInclude(x => x.Asset)
                    .ThenInclude(a => a.Coin)
                .Include(x => x.Mutations)
                    .ThenInclude(x => x.Asset)
                    .ThenInclude(a => a.Account)
                .SingleAsync();

            var mutationsNew = transactionNew.Mutations.OrderBy(x => x.Type).ToList();

            var mutationsToEdit = transactionToEdit.Mutations.OrderBy(x => x.Type).ToList();

            //*** In case of an edit related to a FEE (added or deleted),
            //*** the count of both mutations will NOT be equal which will give an issue when going through
            //*** the mutations side-by-side.
            //*** Adding a dummy FEE mutation with qty 0 will equalize this
            if (mutationsNew.Count != mutationsToEdit.Count)
            {
                NormalizeMutationsForFee(mutationsNew, mutationsToEdit);
            }

            var numberOfMutations = mutationsNew.Count;
            //Go through mutations side by side
            for (var i = 0; i < numberOfMutations; i++)
            {
                var mutationNew = mutationsNew[i];
                var mutationToEdit = mutationsToEdit[i];

                if (IsMutationModified(mutationNew, mutationToEdit))
                {
                    await UpdateMutationAndRecalculateAsset(mutationNew, mutationToEdit);
                    var mutationToRemove = GetZeroFeeMutation(mutationsToEdit);
                    if (mutationToRemove != null)
                    {
                        mutationsToEdit.Remove(mutationToRemove);
                    }
                }
            } // *** end of all mutations

            //*** update Notes and TimeStamp in case that might have changed
            transactionToEdit.Note = transactionNew.Note;
            transactionToEdit.TimeStamp = transactionNew.TimeStamp;
            transactionToEdit.Mutations = mutationsToEdit;

            context.Transactions.Update(transactionToEdit);
            result = await context.SaveChangesAsync();

            //*** reflect type 'Transaction' also to 'Transaction' for Binding purpose
            _transactionToEdit.Mutations = transactionToEdit.Mutations;
        }
        catch (Exception ex)
        {
            RejectChanges();
            return new Result<int>(ex);
        }
        finally
        {
            context.ChangeTracker?.Clear();
        }
        return _transactionToEdit.Id;
        

    }

    private static Mutation GetZeroFeeMutation(List<Mutation> mutationsToEdit)
    {
        return mutationsToEdit.SingleOrDefault(x => x.Type == TransactionKind.Fee && x.Qty == 0);
    }

    private static async Task UpdateTransactionMetadataAsync(Transaction transactionNew, Transaction _transactionToEdit, PortfolioContext context)
    {
        //*** proccess only transaction info, no mutations
        var transactionToEdit = await context.Transactions
            .Where(x => x.Id == _transactionToEdit.Id)
            .Include(x => x.Mutations)
            .SingleAsync();

        transactionToEdit.Note = transactionNew.Note;
        transactionToEdit.TimeStamp = transactionNew.TimeStamp;

        context.Transactions.Update(transactionToEdit);
        await context.SaveChangesAsync();

        _transactionToEdit.Note = transactionNew.Note;
        _transactionToEdit.TimeStamp = transactionNew.TimeStamp;
    }

    private static bool IsMutationModified(Mutation mutationNew, Mutation mutationToEdit)
    {
        return !(mutationToEdit.Price.Equals(mutationNew.Price) && mutationToEdit.Qty.Equals(mutationNew.Qty));
    }

    public async Task<Result<int>> DeleteTransaction(Transaction _transactionToDelete)
    {
        var context = Context;
        context.ChangeTracker?.Clear();
        var result = 0;
        try
        {
            var transaction = await context.Transactions
                .Where(x => x.Id == _transactionToDelete.Id)
                .Include(m => m.Mutations)
                .ThenInclude(m => m.Asset)
                .SingleAsync();

            foreach (var mutation in transaction.Mutations.OrderBy(x => x.Type))
            {
                mutation.Asset = (await ReverseAndRecalculateAsset(mutation))
                    .Match(Succ: asset => asset, Fail: err => throw new Exception(err.Message, err)); ;
                context.Mutations.Remove(mutation);
            }
            context.Transactions.Remove(transaction);
            result = context.SaveChanges();
            context.ChangeTracker?.Clear();
            await RemoveAssetsWithoutMutations();
        }
        catch (Exception ex)
        {
            RejectChanges();
            return new Result<int>(ex);
        }
        finally
        {
            context.ChangeTracker?.Clear();
        }
        return _transactionToDelete.Id;
    }
    
    private async Task<Result<bool>> RemoveAssetsWithoutMutations()
    {
        var context = Context;
        context.ChangeTracker?.Clear();
        var result = 0;
        //*** Due to deletion of a transaction it could be that an asset (coin/account combi) doesn't have any mutations left.
        //*** In that case the qty for this coin in that specific account will also be zero and the asset can be removed as well
        try
        {
            var assetsWithoutMutations = await context.Assets
                .Include(m => m.Mutations)
                .Include(c => c.Coin)
                .Where(x => x.Mutations.Count == 0)
                .ToListAsync();
            if (assetsWithoutMutations != null)
            {
                foreach (var asset in assetsWithoutMutations)
                {
                    context.Assets.Remove(asset);
                    //*** if this assets coin does not exists in any other Asset having mutations, then set 'IsAsset' to false
                    var assetCoin = await context.Assets
                        .Where(x => x.Coin.Id == asset.Coin.Id && x.Mutations.Count > 0)
                        .ToListAsync();
                    if (assetCoin is null || assetCoin.Count == 0)
                    {
                        var coin = await context.Coins
                            .Where(x => x.Id == asset.Coin.Id)
                            .SingleAsync();
                        coin.IsAsset = false;
                        context.Coins.Update(coin);
                    }
                }
                result = await context.SaveChangesAsync();
                
            }
        }
        catch (Exception ex)
        {
            RejectChanges();
            return new Result<bool>(ex);
        }
        finally
        {
            context.ChangeTracker?.Clear();
        }

        return result > 0;
    }
    
    private static void NormalizeMutationsForFee(List<Mutation> mutsNew, List<Mutation> mutsToEdit)
    {
        var feeNew = mutsNew.SingleOrDefault(x => x.Type == TransactionKind.Fee);
        var feeToEdit = mutsToEdit.SingleOrDefault(x => x.Type == TransactionKind.Fee);

        Mutation dummyMutation;
        if (feeNew != null && feeToEdit == null)
        {
            dummyMutation = (Mutation)CloneMutation(feeNew);
            dummyMutation.Qty = 0;
            mutsToEdit.Add(dummyMutation);
        }
        else if (feeNew == null && feeToEdit != null)
        {
            dummyMutation = (Mutation)CloneMutation(feeToEdit);
            dummyMutation.Qty = 0;
            mutsNew.Add(dummyMutation);
        }
    }



    private static object CloneMutation(Mutation mut)
    {
        var cloneMut = new Mutation();
        var properties = mut.GetType().GetProperties();
        foreach (var property in properties)
        {
            var value = property.GetValue(mut);
            if (cloneMut.GetType().GetProperty(property.Name) is PropertyInfo prop)
            {
                prop.SetValue(cloneMut, value);
            }
        }
        return cloneMut;
    }
    private void RejectChanges()
    {
        var context = Context;
        foreach (var entry in context.ChangeTracker.Entries())
        {
            switch (entry.State)
            {
                case EntityState.Modified:
                case EntityState.Deleted:
                    entry.State = EntityState.Modified; //Revert changes made to deleted entity.
                    entry.State = EntityState.Unchanged;
                    break;
                case EntityState.Added:
                    entry.State = EntityState.Detached;
                    break;
            }
        }
    }
    

    public async Task<List<Transaction>> GetTransactionsByAsset(int assetId)
    {
        var context = Context;
        if (assetId <= 0) { return new List<Transaction>(); }
        try
        {
            var assetTransactions = await context.Mutations
                .Where(c => c.Asset.Id == assetId)
                .Include(t => t.Transaction)
                .ThenInclude(m => m.Mutations)
                .ThenInclude(a => a.Asset)
                .ThenInclude(ac => ac.Account)
                .GroupBy(g => g.Transaction.Id)

                .Select(grouped => new Transaction
                {
                    Id = grouped.Key,
                    RequestedAsset = grouped.Select(a => a.Asset).Where(w => w.Id == assetId).SingleOrDefault() ?? new Asset(),
                    TimeStamp = grouped.Select(t => t.Transaction.TimeStamp).SingleOrDefault(),
                    Note = grouped.Select(t => t.Transaction.Note).SingleOrDefault() ?? string.Empty,
                    Mutations = grouped.Select(t => t.Transaction.Mutations).SingleOrDefault() ?? new List<Mutation>(),
                })
                .OrderByDescending(o => o.Id)
                .ToListAsync();

            foreach(var item in assetTransactions)
            {
                item.ExtractDetailsFromMutations();
            }
            assetTransactions ??= [];

            return assetTransactions;
        }
        catch (Exception ex)
        {
            return new List<Transaction>();
        }
    }

    public async Task<List<Transaction>> GetTransactionsByCoin(int coinId)
    {
        var context = Context;
        if (coinId <= 0) { return []; }
        try
        {
            var coinTransactions = await context.Mutations
                .Where(c => c.Asset.Coin.Id == coinId)
                .Include(t => t.Transaction)
                .ThenInclude(m => m.Mutations)
                .ThenInclude(a => a.Asset)
                .ThenInclude(ac => ac.Account)
                .GroupBy(g => g.Transaction.Id)

                .Select(grouped => new Transaction
                {
                    Id = grouped.Key,
                    RequestedAsset = grouped.Select(a => a.Asset).SingleOrDefault(w => w.Coin.Id == coinId) ?? new Asset(),
                    TimeStamp = grouped.Select(t => t.Transaction.TimeStamp).SingleOrDefault(),
                    Note = grouped.Select(t => t.Transaction.Note).SingleOrDefault() ?? string.Empty,
                    Mutations = grouped.Select(t => t.Transaction.Mutations).SingleOrDefault() ?? new List<Mutation>(),
                })
                .OrderByDescending(o => o.Id)
                .ToListAsync();

            foreach (var item in coinTransactions)
            {
                item.ExtractDetailsFromMutations();
            }
            coinTransactions ??= [];
            return coinTransactions;
        }
        catch (Exception ex)
        {
            return new List<Transaction>();
        }
    }


    private static Result<Asset> RecalculateAsset(Mutation mutation, Asset asset)
    {
        try
        {
            switch (mutation.Direction.ToString())
            {
                case "In":
                    if ((asset.Qty + mutation.Qty) != 0) //** prevent divide by zero
                    {
                        asset.AverageCostPrice = ((asset.Qty * asset.AverageCostPrice) + (mutation.Qty * mutation.Price)) / (asset.Qty + mutation.Qty);
                        asset.Qty += mutation.Qty;
                    }
                    else
                    {
                        asset.AverageCostPrice = 0;
                        asset.Qty = 0;
                    }
                    break;
                case "Out":
                    //*** OUT flow does not affect the averageCostPrice of the remaining qty. So no calculation needed for this.
                    //asset.Qty -= mutation.Qty;
                    asset.Qty = SubtractQuantity(asset.Qty, mutation.Qty);

                    //*** if very small amount remains then set it to zero. Might be a precision failure
                    if (Math.Abs(asset.Qty) < 0.0001
                        && asset.Coin is not null
                        && asset.Coin.Price > 0
                        && (asset.Coin.Price * Math.Abs(asset.Qty)) < 0.01)
                    {
                        asset.Qty = 0;
                        asset.AverageCostPrice = 0;
                    }
                    if (asset.Qty < 0)
                    {
                        return new Result<Asset>(new InvalidOperationException($"Insufficient quantity for {asset.Coin.Symbol}."));
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            return new Result<Asset>(ex);
        }
        return asset;
    }


    public static bool AreApproximatelyEqual(double left, double right)
    {
        const double QuantityTolerance = 1e-12;
        return Math.Abs(left - right) <= QuantityTolerance;
    }

    public static double SubtractQuantity(double left, double right)
    {
        //*** double calculations could give very small values where you expect 0
        //*** e.g. 0.02 - 0.015 -> 0.0050000000000000001 or 0.02 - 0.02 -> 0.0000000000000000001
        //*** not worth to migrate all to decimal instead of double
        const double QuantityTolerance = 1e-12;
        var result = left - right;
        return Math.Abs(result) < QuantityTolerance ? 0 : result;
    }



    private async Task<Result<Asset>> ReverseAndRecalculateAsset(Mutation mutationNew, Mutation mutationToEdit)
    {
        var hasPersistedAssets = EnsureMutationsHavePersistedAssets(mutationNew, mutationToEdit).IfFail(false);
        if (!hasPersistedAssets)
        {
            return new Result<Asset>(new InvalidOperationException($"Mutations cannot have non-persisted assets"));
        }


        var context = Context;
        Asset asset;
        try
        {
            asset = await context.Assets
                .Where(x => x.Id == mutationToEdit.Asset.Id)
                .SingleAsync();

            //*** the only difference between the old and new mutation can be the 'qty' and/or 'price'
            //*** in case of a difference both old qty and price will be reverted,
            //*** followed by applying the new qty and price
            switch (mutationNew.Direction.ToString())
            {
                case "In":
                    //*** revert old
                    if (SubtractQuantity(asset.Qty, mutationToEdit.Qty) != 0)
                    {
                        asset.AverageCostPrice = ((asset.Qty * asset.AverageCostPrice) - (mutationToEdit.Qty * mutationToEdit.Price)) / (asset.Qty - mutationToEdit.Qty);
                        asset.Qty -= mutationToEdit.Qty;
                        //*** if very small amount remains then set it to zero. Might be a precision failure
                        if (Math.Abs(asset.Qty) < 0.0001
                            && asset.Coin is not null
                            && asset.Coin.Price > 0
                            && (asset.Coin.Price * Math.Abs(asset.Qty)) < 0.01)
                        {
                            asset.Qty = 0;
                            asset.AverageCostPrice = 0;
                        }
                    }
                    else
                    {
                        asset.AverageCostPrice = 0;
                        asset.Qty = 0;
                    }
                    //*** apply new
                    if (asset.Qty + mutationNew.Qty != 0)
                    {
                        asset.AverageCostPrice = ((asset.Qty * asset.AverageCostPrice) + (mutationNew.Qty * mutationNew.Price)) / (asset.Qty + mutationNew.Qty);
                        asset.Qty += mutationNew.Qty;
                    }
                    else
                    {
                        asset.AverageCostPrice = 0;
                        asset.Qty = 0;
                    }
                    //*** check if final Qty is positive.
                    if (asset.Qty < 0)
                    {
                        return new Result<Asset>(new InvalidOperationException($"Transaction reversed! \r\nInsufficient quantity remains for {asset.Coin.Symbol} in {asset.Account.Name}."));
                    }
                    break;
                case "Out":
                    //*** revert old
                    //*** OUT flow does not affect the averageCostPrice of the remaining qty. So no calculation needed for this.
                    asset.Qty += mutationToEdit.Qty;
                    //*** apply new
                    asset.Qty = SubtractQuantity(asset.Qty, mutationNew.Qty);
                    //asset.Qty -= mutationNew.Qty;
                    //*** if very small amount remains then set it to zero. Might be a precision failure
                    if (Math.Abs(asset.Qty) < 0.0001 && asset.Coin is not null && asset.Coin.Price > 0 && (asset.Coin.Price * Math.Abs(asset.Qty)) < 0.01)
                    {
                        asset.Qty = 0;
                        asset.AverageCostPrice = 0;
                    }
                    if (asset.Qty < 0)
                    {
                        return new Result<Asset>(new InvalidOperationException($"Transaction reversed! \r\nInsufficient quantity remains for {asset.Coin.Symbol} in {asset.Account.Name}."));
                    }
                    break;
            }

        }
        catch (Exception ex)
        {
            return new Result<Asset>(ex);
        }
        return asset;
    }
    private async Task<Result<Asset>> ReverseAndRecalculateFee(Mutation mutationNew, Mutation mutationToEdit)
    {
        var hasPersistedAssets = EnsureMutationsHavePersistedAssets(mutationNew, mutationToEdit).IfFail(false);
        if (!hasPersistedAssets)
        {
            return new Result<Asset>(new InvalidOperationException($"Mutations cannot have non-persisted assets"));
        }

        var context = Context;
        Asset assetNew;
        try
        {
            if (mutationToEdit.Asset.Id != mutationNew.Asset.Id || mutationToEdit.Qty != mutationNew.Qty)
            {
                //*** FEE is always "OUT":
                //*** revert old
                var assetOld = await context.Assets
                    .Where(x => x.Id == mutationToEdit.Asset.Id)
                    .SingleAsync();

                assetOld.Qty += mutationToEdit.Qty;
                //*** apply new
                
                assetNew = await context.Assets
                    .Where(x => x.Coin.Symbol.ToLower() == mutationNew.Asset.Coin.Symbol.ToLower() && x.Account.Name.ToLower() == mutationNew.Asset.Account.Name.ToLower())
                    .SingleAsync();
                //assetNew.Qty -= mutationNew.Qty;
                assetNew.Qty = SubtractQuantity(assetNew.Qty, mutationNew.Qty);
                //*** if very small amount remains then set it to zero. Might be a precision failure
                if (Math.Abs(assetNew.Qty) < 0.0001 && assetNew.Coin is not null && assetNew.Coin.Price > 0 && (assetNew.Coin.Price * Math.Abs(assetNew.Qty)) < 0.01)
                {
                    assetNew.Qty = 0;
                    assetNew.AverageCostPrice = 0;
                }
                if (assetNew.Qty < 0)
                {
                    return new Result<Asset>(new InvalidOperationException($"Transaction reversed! \r\nInsufficient quantity remains for {assetNew.Coin.Symbol} in {assetNew.Account.Name}."));
                }
                
            }
            else //*** if nothing has changed then assure that 'assetNew' is set to its actual value instead of returning null
            {
                assetNew = await context.Assets
                    .Where(x => x.Id == mutationToEdit.Asset.Id)
                    .SingleAsync();
            }
        }
        catch (Exception ex)
        {
            return new Result<Asset>(ex);
        }
        return assetNew;
    }

    private static Result<bool> EnsureMutationsHavePersistedAssets(Mutation mutationNew, Mutation mutationToEdit)
    {
        if (mutationToEdit.Asset?.Id <= 0)
        {
            return new Result<bool>(new InvalidOperationException("The edited mutation has no persisted asset."));
        }

        if (mutationNew.Asset?.Id <= 0)
        {
            return new Result<bool>(new InvalidOperationException("The new mutation has no persisted asset."));
        }

        return true;
    }

    private static Result<Asset> CreateNewAsset(PortfolioContext? context, Mutation mutation)
    {
        Asset asset;
        try
        {
            var coin = context.Coins.Where(x => x.Id == mutation.Asset.Coin.Id).Include(x => x.PriceLevels).Include(x => x.Narrative).Single(); //.First();
            var account = context.Accounts.Where(x => x.Id == mutation.Asset.Account.Id).Single();   //.First();

            if (mutation.Direction == MutationDirection.In) // && currentAsset == NULL
            {
                mutation.Asset.Coin = coin;
                mutation.Asset.Account = account;
                mutation.Asset.AverageCostPrice = mutation.Price;
                mutation.Asset.Qty = mutation.Qty;
                mutation.Asset.Coin.IsAsset = true;
                //*** keep track of newly added asset, because this asset is not yet to be found in the dbcontext
                asset = new Asset();
                asset = mutation.Asset;
            }
            else //*** in case something went wrong... MutationDirection.OUT WHICH CAN'T BE
            {
                return new Result<Asset>(new InvalidOperationException());
            }
            return asset;
        }
        catch (Exception ex)
        {
            return new Result<Asset>(ex);
        }
    }
    private async Task<Result<Asset>> ReverseAndRecalculateAsset(Mutation mutation)
    {
        var context = Context;
        Asset asset;
        try
        {
            asset = await context.Assets.Where(x => x.Id == mutation.Asset.Id).SingleAsync();
            switch (mutation.Direction.ToString())
            {
                case "In": //*** revert IN, so subtract instead of add
                    if (asset.Qty - mutation.Qty != 0)
                    {
                        asset.AverageCostPrice = ((asset.Qty * asset.AverageCostPrice) - (mutation.Qty * mutation.Price)) / (asset.Qty - mutation.Qty);
                        asset.Qty = SubtractQuantity(asset.Qty, mutation.Qty);
                        //*** if very small amount remains then set it to zero. Might be a precision failure
                        if (Math.Abs(asset.Qty) < 0.0001
                            && asset.Coin is not null
                            && asset.Coin.Price > 0
                            && (asset.Coin.Price * Math.Abs(asset.Qty)) < 0.01)
                        {
                            asset.Qty = 0;
                            asset.AverageCostPrice = 0;
                        }
                    }
                    else
                    {
                        asset.AverageCostPrice = 0;
                        asset.Qty = 0;
                    }
                    if (asset.Qty < 0)
                    {
                        return new Result<Asset>(new InvalidOperationException($"Transaction reversed! \r\nInsufficient quantity remains for {asset.Coin.Symbol} in {asset.Account.Name}."));
                    }
                    break;
                case "Out": //*** Revert OUT, so add instead of subtract
                    //***OUT flow does not affect the averageCostPrice of the remaining qty. So no calculation needed for this.
                    asset.Qty += mutation.Qty;
                    break;
            }
        }
        catch (Exception ex)
        {
            return new Result<Asset>(ex);
        }
        return asset;
    }

    public void ReloadValues()
    {
        var tempList = ListAssetTransactions;
        ListAssetTransactions = null;
        ListAssetTransactions = tempList;

    }

    private async Task UpdateMutationAndRecalculateAsset(Mutation mutationNew, Mutation mutationToEdit)
    {
        if (mutationToEdit.Type != TransactionKind.Fee)
        {
            mutationToEdit.Asset = (await ReverseAndRecalculateAsset(mutationNew, mutationToEdit))
                .Match(
                    Succ: asset => asset, 
                    Fail: err => throw new Exception(err.Message, err)
                    );

            mutationToEdit.Qty = mutationNew.Qty;
            mutationToEdit.Price = mutationNew.Price;
        }
        else // if 'Fee'
        {
            mutationToEdit.Asset = (await ReverseAndRecalculateFee(mutationNew, mutationToEdit))
                .Match(Succ: asset => asset, Fail: err => throw new Exception(err.Message, err));
            mutationToEdit.Qty = mutationNew.Qty;
        }
    }


    private static Result<bool> ValidateTransaction(Transaction transaction, Transaction? original = null)
    {
        if (transaction is null || transaction.Mutations is null || transaction.Mutations.Count == 0)
        {
            return new Result<bool>(new ArgumentException("Transaction must contain at least one mutation."));
        }

        var mutations = transaction.Mutations.ToList();

        if (mutations.Any(x => x.Qty < 0))
        {
            return new Result<bool>(new ArgumentException("Mutation quantities cannot be negative."));
        }

        if (original is not null)
        {
            //*** check if immutable fields haven't been modified somehow
            original.ExtractDetailsFromMutations();
            transaction.ExtractDetailsFromMutations();
            var originalDetails = original.Details;
            var editedDetails = transaction.Details;

            if (editedDetails is null)
            {
                return new Result<bool>(new ArgumentException("Edited transaction details are missing."));
            }

            if (originalDetails.TransactionType != editedDetails.TransactionType
                || originalDetails.CoinASymbol != editedDetails.CoinASymbol
                || originalDetails.CoinAName != editedDetails.CoinAName
                || originalDetails.CoinBSymbol != editedDetails.CoinBSymbol
                || originalDetails.CoinBName != editedDetails.CoinBName
                || originalDetails.AccountFrom != editedDetails.AccountFrom
                || originalDetails.AccountTo != editedDetails.AccountTo)
            {
                return new Result<bool>(new InvalidOperationException("Immutable transaction fields cannot be modified."));
            }
        }

        var first = mutations.First();
        var type = first.Type;

        if (mutations.Any(x => x.Type == TransactionKind.Fee) && type != TransactionKind.Fee)
        {
            if (type is not (TransactionKind.Buy or TransactionKind.Sell or TransactionKind.Convert or TransactionKind.Transfer))
            {
                return new Result<bool>(new ArgumentException("Fee is only valid on buy, sell, convert, or transfer transactions."));
            }
        }

        switch (type)
        {
            case TransactionKind.Deposit:
            case TransactionKind.Withdraw:
                if (mutations.Count != 1)
                {
                    return new Result<bool>(new ArgumentException($"{type} must contain exactly one mutation."));
                }

                var direction = type == TransactionKind.Deposit
                    ? MutationDirection.In
                    : MutationDirection.Out;

                if (first.Direction != direction)
                {
                    return new Result<bool>(new ArgumentException($"{type} has an invalid mutation direction."));
                }

                break;

            case TransactionKind.Transfer:
                if (mutations.Count is < 2 or > 3)
                {
                    return new Result<bool>(new ArgumentException("Transfer must contain two mutations and may contain one fee."));
                }

                if (!mutations.Where(x => x.Type == TransactionKind.Transfer)
                    .Select(x => x.Direction)
                    .OrderBy(x => x)
                    .SequenceEqual([MutationDirection.In, MutationDirection.Out]))
                {
                    return new Result<bool>(new ArgumentException("Transfer must contain one IN and one OUT mutation."));
                }

                break;

            case TransactionKind.Buy:
            case TransactionKind.Sell:
            case TransactionKind.Convert:
                var regularMutations = mutations.Where(x => x.Type != TransactionKind.Fee).ToList();

                if (regularMutations.Count != 2)
                {
                    return new Result<bool>(new ArgumentException($"{type} must contain exactly one IN and one OUT mutation."));
                }

                if (regularMutations.Count(x => x.Direction == MutationDirection.In) != 1
                    || regularMutations.Count(x => x.Direction == MutationDirection.Out) != 1)
                {
                    return new Result<bool>(new ArgumentException($"{type} must contain exactly one IN and one OUT mutation."));
                }

                break;

            case TransactionKind.Fee:
                return new Result<bool>(new ArgumentException("A transaction cannot contain only a fee mutation."));
        }

        var fees = mutations.Where(x => x.Type == TransactionKind.Fee).ToList();

        if (fees.Count > 1)
        {
            return new Result<bool>(new ArgumentException("A transaction cannot contain more than one fee mutation."));
        }

        if (fees.Count == 1)
        {
            var fee = fees.Single();

            if (fee.Direction != MutationDirection.Out)
            {
                return new Result<bool>(new ArgumentException("A fee mutation must have OUT direction."));
            }

            if (fee.Qty <= 0)
            {
                return new Result<bool>(new ArgumentException("A fee quantity must be greater than zero."));
            }
        }

        if (mutations.Any(x => x.Type != TransactionKind.Fee && x.Qty <= 0))
        {
            return new Result<bool>(new ArgumentException("Transaction mutation quantities must be greater than zero."));
        }

        return new Result<bool>(true);
    }




}
