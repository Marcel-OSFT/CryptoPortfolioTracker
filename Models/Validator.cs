using CryptoPortfolioTracker.Extensions;
using Microsoft.UI.Dispatching;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;


namespace CryptoPortfolioTracker.Models;

public partial class Validator : BaseModel, INotifyPropertyChanged
{
    private Task? validationTask;
    private readonly CancellationTokenSource tokenSource2 = new();
    private readonly DispatcherQueue dispatcherQueue;
    public Validator(int numberOfItemsToValidate)
    {
        dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        EntryCollection = new ObservableCollection<bool>();
        RegisterValidationItems(numberOfItemsToValidate);
        IsAllEntriesValid = false;
    }
    [ObservableProperty] public partial ObservableCollection<bool> EntryCollection { get; set; }

    private List<int>? entriesToValidate;

    public void RegisterEntriesToValidate(int[] index)
    {
        entriesToValidate = new List<int>();
        foreach (var i in index)
        {
            entriesToValidate.Add(i);
        }
    }
    public void UnRegisterEntriesToValidate(int[] index)
    {
        if (entriesToValidate is null) return;
        foreach (var i in index)
        {
            entriesToValidate.Remove(i);
        }
    }

    private bool isAllEntriesValid;
    public bool IsAllEntriesValid
    {
        get => isAllEntriesValid;
        set
        {
            if (value == isAllEntriesValid)
            {
                return;
            }
            isAllEntriesValid = value;
            OnPropertyChanged();
        }
    }

    public void Start()
    {
        validationTask ??= ValidateEntriesAsync();
    }

    public async Task StopAsync()
    {
        await tokenSource2.CancelAsync();

        if (validationTask is not null)
        {
            try
            {
                await validationTask;
            }
            catch (OperationCanceledException) when (tokenSource2.IsCancellationRequested)
            {
                // Task was canceled, no action needed
            }
        }

        tokenSource2.Dispose();
    }

    private void RegisterValidationItems(int numberOfPropertiesToValidate)
    {
        //** Bind 'IsValid..' properties with Validator.IsValidEntry[x] in your XAML
        //88 example:   IsEntryMatched="{Binding Validator.IsValidEntry[0], Mode=TwoWay}"

        for (var i = 1; i <= numberOfPropertiesToValidate; i++)
        {
            EntryCollection.Add(false);
        }
    }
    private async Task ValidateEntriesAsync()
    {
        var ct = tokenSource2.Token;
        while (!ct.IsCancellationRequested)
        {
            var invalidEntries = 0;

            if (entriesToValidate is not null)
            {
                foreach (var entry in entriesToValidate)
                {
                    invalidEntries = !EntryCollection[entry] ? invalidEntries + 1 : invalidEntries;
                }
            }
            IsAllEntriesValid = invalidEntries == 0;

            await Task.Delay(500, tokenSource2.Token);
                
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnPropertyChanged([CallerMemberName] string? name = null)
    {
        dispatcherQueue.TryEnqueue(() =>
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        },
        exception =>
        {
            throw new Exception(exception.Message);
        });
    }


}
