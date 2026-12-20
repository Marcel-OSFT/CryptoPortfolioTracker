using LanguageExt;
using LanguageExt.Common;
using Microsoft.EntityFrameworkCore;
using System.Collections.ObjectModel;

namespace CryptoPortfolioTracker.Services;

public interface IAccountService
{
    #region Public Methods

    public Task<Result<bool>> AccountHasNoAssets(int accountId);

    Task<bool> AddToListAccounts(Account? newAccount);

    void ClearAccountsByAssetList();

    void ClearAccountsList();

    public Task<Result<bool>> CreateAccount(Account? newAccount);

    bool DoesAccountNameExist(string name);

    public Task<Result<bool>> EditAccount(Account newAccount, Account accountToEdit);

    //Task<Result<AssetAccount>> GetAccountByAsset(int assetId);

    //AssetAccount GetAffectedAccount(Transaction transaction);

    Task<Result<List<AssetAccount>>> GetAssetAccountsByIds(System.Collections.Generic.HashSet<int> Ids);

    bool HasAtLeastOneAccount();

    Task<ObservableCollection<AssetAccount>> PopulateAccountsByAssetList(int coinId);

    Task<ObservableCollection<Account>> PopulateAccountsList();

    public Task<Result<bool>> RemoveAccount(int accountId);

    Task<bool> RemoveFromListAccounts(int accountId);

    Task<ObservableCollection<Account>> UpdateListAccounts(Account? account);

    Task UpdateListAssetAccount(Transaction transaction);

    #endregion Public Methods
}

public partial class AccountService : ObservableObject, IAccountService
{
    #region Private Fields

    private readonly IAppState _appState;

    #endregion Private Fields

    #region Private Properties

    private PortfolioContext Context => _appState.Context;
    private ObservableCollection<Account>? ListAccounts { get; set; } = [];
    private ObservableCollection<AssetAccount>? ListAssetAccounts { get; set; } = [];

    #endregion Private Properties

    #region Public Constructors

    public AccountService(IAppState appState)
    {
        _appState = appState;
        _appState.ContextChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Context));
        };
    }

    #endregion Public Constructors

    #region Public Methods

    public async Task<Result<bool>> AccountHasNoAssets(int accountId)
    {
        var context = Context;
        Account account;
        if (accountId <= 0) { return false; }
        try
        {
            account = await context.Accounts
                .AsNoTracking()
                .Include(x => x.Assets)
                .SingleAsync(c => c.Id == accountId);   
        }
        catch (Exception ex)
        {
            return new Result<bool>(ex);
        }
        return account.Assets == null || account.Assets.Count == 0;
    }

    public async Task<bool> AddToListAccounts(Account? newAccount)
    {
        if (newAccount is null) { return false; }
        ListAccounts ??= [];
        try
        {
            ListAccounts.Add(newAccount);
        }
        catch (Exception) { return false; }

        return true;
    }

    public void ClearAccountsByAssetList()
    {
        ListAssetAccounts = null;
        OnPropertyChanged(nameof(ListAssetAccounts));
    }

    public void ClearAccountsList()
    {
        ListAccounts = null;
        OnPropertyChanged(nameof(ListAccounts));
    }

    public async Task<Result<bool>> CreateAccount(Account? newAccount)
    {
        var context = Context;
        context.ChangeTracker.Clear();
        bool _result;

        if (newAccount == null) { return false; }
        try
        {
            context.Accounts.Add(newAccount);
            _result = await context.SaveChangesAsync() > 0;
        }
        catch (Exception ex)
        {
            return new Result<bool>(ex);
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
        return _result;
    }

    public bool DoesAccountNameExist(string name)
    {
        var context = Context;
        try
        {
            return context.Accounts
                .AsNoTracking()
                .Any(x => EF.Functions.Collate(x.Name, "NOCASE") == name);
        }
        catch (Exception)
        {
            return false;
        }
    }

    public async Task<Result<bool>> EditAccount(Account newAccount, Account accountToEdit)
    {
        var context = Context;
        context.ChangeTracker.Clear();
        bool _result;
        if (newAccount == null || newAccount.Name == "" || accountToEdit == null) { return false; }
        try
        {
            var account = await context.Accounts
                .SingleAsync(x => x.Id == accountToEdit.Id);

            account.Name = newAccount.Name;
            account.About = newAccount.About;
            context.Accounts.Update(account);
            _result = await context.SaveChangesAsync() > 0;
        }
        catch (Exception ex)
        {
            return new Result<bool>(ex);
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
        return _result;
    }

    //public async Task<Result<AssetAccount>> GetAccountByAsset(int assetId)
    //{
    //    var context = Context;
    //    if (assetId <= 0) { return new AssetAccount(); }
    //    AssetAccount? assetAccount;
    //    try
    //    {
    //        assetAccount = await context.Assets
    //            .AsNoTracking()
    //            .Where(c => c.Id == assetId)
    //            .Include(x => x.Coin)
    //            .Include(a => a.Account)
    //            .Select(assets => new AssetAccount
    //            {
    //                Qty = assets.Qty,
    //                Name = assets.Account.Name,
    //                Symbol = assets.Coin.Symbol,
    //                AssetId = assets.Id,
    //            }).SingleOrDefaultAsync();
    //    }
    //    catch (Exception ex)
    //    {
    //        return new Result<AssetAccount>(ex);
    //    }

    //    return new Result<AssetAccount>(assetAccount);
    //}

    //public AssetAccount GetAffectedAccount(Transaction transaction)
    //{
    //    if (ListAssetAccounts == null && transaction.RequestedAsset == null)
    //    {
    //        throw new InvalidOperationException("ListAssetAccounts or RequestedAsset is null");
    //    }

    //    return ListAssetAccounts.Single(t => t.AssetId == transaction.RequestedAsset.Id);
    //}

    public async Task<Result<List<AssetAccount>>> GetAssetAccountsByIds(System.Collections.Generic.HashSet<int> Ids)
    {
        var context = Context;
        if (Ids is null) { return new(); }
        List<AssetAccount>? assetAccounts;

        try
        {
            assetAccounts = await context.Assets
                .AsNoTracking()
                .Where(x => Ids.Contains(x.Id))
                .Select(x => new AssetAccount
                {
                    Qty = x.Qty,
                    Name = x.Account.Name,
                    Symbol = x.Coin.Symbol,
                    AssetId = x.Id
                })
                .ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<AssetAccount>>(ex);
        }

        return new Result<List<AssetAccount>>(assetAccounts);
    }

    public bool HasAtLeastOneAccount()
    {
        var context = Context;

        if (context is not null)
        {
            return context.Accounts.Any();
        }

        return false;
    }

    public async Task<ObservableCollection<AssetAccount>> PopulateAccountsByAssetList(int coinId)
    {
        var getResult = await GetAccountsByAsset(coinId);
        ListAssetAccounts = getResult.Match(
            list => [with(list.OrderByDescending(x => x.Qty))],
            err => new ObservableCollection<AssetAccount>()
        );

        return ListAssetAccounts;
    }

    public async Task<ObservableCollection<Account>> PopulateAccountsList()
    {
        var getAccountsResult = await GetAccounts();
        ListAccounts = getAccountsResult.Match(
            list => [with(list.OrderByDescending(x => x.TotalValue))],
            err => new ObservableCollection<Account>()
        );
        return ListAccounts;
    }

    public async Task<Result<bool>> RemoveAccount(int accountId)
    {
        var context = Context;
        context.ChangeTracker.Clear();
        bool _result;
        if (accountId <= 0) { return false; }
        try
        {
            var account = await context.Accounts.SingleAsync(x => x.Id == accountId);
            context.Accounts.Remove(account);
            _result = await context.SaveChangesAsync() > 0;
        }
        catch (Exception ex)
        {
            return new Result<bool>(ex);
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
        return _result;
    }

    public async Task<bool> RemoveFromListAccounts(int accountId)
    {
        if (ListAccounts is null || !ListAccounts.Any()) { return false; }
        try
        {
            var account = ListAccounts.Single(x => x.Id == accountId);
            ListAccounts.Remove(account);
        }
        catch (Exception)
        {
            return false;
        }
        return true;
    }

    public async Task<ObservableCollection<Account>> UpdateListAccounts(Account? account)
    {
        ObservableCollection<Account> updated = [];

        if (account is null) { return []; }
        ListAccounts ??= [];
        try
        {
            var context = Context;

            var accountToUpdate = ListAccounts.Single(x => x.Id == account.Id);
            var updatedAccount = await context.Accounts.AsNoTracking()
                .Include(x => x.Assets)
                    .ThenInclude(c => c.Coin)
                .SingleOrDefaultAsync(x => x.Id == account.Id);

            var index = ListAccounts.IndexOf(accountToUpdate);
            ListAccounts[index].Name = updatedAccount?.Name;
            ListAccounts[index].About = updatedAccount?.About;

            updated.Add(updatedAccount);
        }
        catch (Exception) { return []; }

        return updated;
    }

    public async Task UpdateListAssetAccount(Transaction transaction)
    {
        if (transaction == null) return;
        if (ListAssetAccounts is null || !ListAssetAccounts.Any())
        {
            ListAssetAccounts = [];
        }

        (AssetAccount? toRemove, AssetAccount? toAdd, List<AssetAccount> toUpdate) = await ResolveAffectedAssetAccounts(transaction);

        if (toRemove is not null)
        {
            var item = ListAssetAccounts.FirstOrDefault(x => x.AssetId == toRemove.AssetId);
            if (item is not null)
            {
                ListAssetAccounts.Remove(toRemove);
            }
        }
        if (toAdd is not null)
        {
            ListAssetAccounts.Add(toAdd);
        }
        if (toUpdate is not null && toUpdate.Any())
        {
            foreach (var assetAccount in toUpdate)
            {
                var item = ListAssetAccounts.SingleOrDefault(x => x.AssetId == assetAccount.AssetId);
                var index = ListAssetAccounts.IndexOf(item);
                if (index >= 0)
                {
                    ListAssetAccounts[index] = assetAccount;
                }
            }
        }

        return;
    }

    #endregion Public Methods

    #region Private Methods

    private async Task<Result<List<Account>>> GetAccounts()
    {
        var context = Context;
        List<Account> accounts;
        try
        {
            accounts = await context.Accounts
                .AsNoTracking()
                .Include(x => x.Assets)
                .ThenInclude(c => c.Coin)
                .ToListAsync();

            if (accounts == null || accounts.Count == 0) { return new List<Account>(); }

            foreach (var account in accounts)
            {
                account.CalculateTotalValue();
                account.IsHoldingAsset = account.Assets != null && account.Assets.Count > 0;
            }
        }
        catch (Exception ex)
        {
            return new Result<List<Account>>(ex);
        }
        return accounts;
    }

    private async Task<Result<List<AssetAccount>>> GetAccountsByAsset(int coinId)
    {
        var context = Context;
        if (coinId <= 0) { return new List<AssetAccount>(); }
        List<AssetAccount> assetAccounts;
        try
        {
            assetAccounts = await context.Assets
                .AsNoTracking()
                .Where(c => c.Coin.Id == coinId)
                .Include(x => x.Coin)
                .Include(a => a.Account)
                .Select(assets => new AssetAccount
                {
                    Qty = assets.Qty,
                    Name = assets.Account.Name,
                    Symbol = assets.Coin.Symbol,
                    AssetId = assets.Id,
                }).ToListAsync();
        }
        catch (Exception ex)
        {
            return new Result<List<AssetAccount>>(ex);
        }
        assetAccounts ??= [];

        return assetAccounts;
    }

    private async Task<(AssetAccount? Remove, AssetAccount? Add, List<AssetAccount> Update)> ResolveAffectedAssetAccounts(Transaction transaction)
    {
        //*** get required info
        var affectedAssetAccountIds = transaction.Mutations
            .Select(x => x.Asset.Id).ToHashSet();

        List<AssetAccount> contextAssetAccounts = (await GetAssetAccountsByIds(affectedAssetAccountIds)).IfFail(_ => []);
        var contextAssetAccountIds = contextAssetAccounts.Select(x => x.AssetId).ToHashSet();

        var existingAssetAccounts = ListAssetAccounts
            .Where(x => affectedAssetAccountIds.Contains(x.AssetId))
            .ToList();

        var existingAssetAccountIds = existingAssetAccounts.Select(x => x.AssetId).ToHashSet();

        //*** now we can determine Remove, Add and Update portions
        var assetAccountToRemove = existingAssetAccounts.FirstOrDefault(x => !contextAssetAccountIds.Contains(x.AssetId));
        var assetAccountToAdd = contextAssetAccounts.FirstOrDefault(x => !existingAssetAccountIds.Contains(x.AssetId));

        var assetAccountsToUpdate = new List<AssetAccount>();
        foreach (var assetAccount in existingAssetAccounts.Where(x => contextAssetAccountIds.Contains(x.AssetId)))
        {
            var updatedResult = contextAssetAccounts.FirstOrDefault(x => x.AssetId == assetAccount.AssetId);
            if (updatedResult is not null)
            {
                assetAccountsToUpdate.Add(updatedResult);
            }
        }

        return (assetAccountToRemove, assetAccountToAdd, assetAccountsToUpdate);
    }

    #endregion Private Methods
}