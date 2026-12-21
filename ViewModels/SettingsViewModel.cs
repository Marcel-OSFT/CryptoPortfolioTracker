using CommunityToolkit.Mvvm.Messaging;
using System.Security.Cryptography;
using Windows.Security.Credentials;

namespace CryptoPortfolioTracker.ViewModels;

public partial class SettingsViewModel : BaseViewModel
{
    public Settings AppSettings => base._appSettings; // expose AppSettings publicly so that it can be used in dialogs called by this ViewModel

    [ObservableProperty] public partial string Password { get; set; } = string.Empty;
    [ObservableProperty] public partial string DuressPassword { get; set; } = string.Empty;
    [ObservableProperty] public partial string CurrentPassword { get; set; } = string.Empty;
    [ObservableProperty] public partial string NewPassword { get; set; } = string.Empty;
    [ObservableProperty] public partial string CurrentDuressPassword { get; set; } = string.Empty;
    [ObservableProperty] public partial string NewDuressPassword { get; set; } = string.Empty;
    [ObservableProperty] public partial ElementTheme AppTheme { get; set; } = ElementTheme.Default;
    [ObservableProperty] public partial int NumberFormatIndex { get; set; }
    [ObservableProperty] public partial int AppCultureIndex { get; set; }
    [ObservableProperty] public partial int CurrencyIndex { get; set; }
    [ObservableProperty] public partial double FontSize { get; set; }
    [ObservableProperty] public partial bool IsCheckForUpdate { get; set; }
    [ObservableProperty] public partial bool IsScrollBarsExpanded { get; set; }
    [ObservableProperty] public partial bool AreValuesMasked { get; set; }
    [ObservableProperty] public partial bool IsPasswordSet { get; set; }
    [ObservableProperty] public partial bool IsDuressPasswordSet { get; set; }
    [ObservableProperty] public partial bool IsCardExpanded { get; set; } = false;
    [ObservableProperty] public partial bool IsCardEnabled { get; set; } = true;

    partial void OnAreValuesMaskedChanged(bool value) => AppSettings.AreValuesMasked = value;

    partial void OnIsScrollBarsExpandedChanged(bool value) => AppSettings.IsScrollBarsExpanded = value;

    partial void OnIsCheckForUpdateChanged(bool value) => AppSettings.IsCheckForUpdate = value;

    partial void OnFontSizeChanged(double value) => AppSettings.FontSize = (AppFontSize)value;

    partial void OnCurrencyIndexChanged(int value) => SetCurrencyFromIndex(value);

    //partial void OnAppCultureIndexChanged(int value) => SetCulturePreferenceFromIndex(value);

    partial void OnAppThemeChanged(ElementTheme value)
    {
        AppSettings.AppTheme = value;

        if (MainWindow.Current?.Content is FrameworkElement root)
        {
            root.RequestedTheme = value;
        }
    }

    partial void OnNumberFormatIndexChanged(int value) => SetNumberSeparatorsFromIndex(value);

    public SettingsViewModel(Settings appSettings, IDialogService dialogService, IMessenger messenger) : base(appSettings, dialogService, messenger)
    {
        Logger = Log.Logger.ForContext(Constants.SourceContextPropertyName, typeof(SettingsViewModel).Name.PadRight(22));
        InitializeFields();
    }

    private void InitializeFields()
    {
        IsCheckForUpdate = AppSettings.IsCheckForUpdate;
        FontSize = (double)AppSettings.FontSize;
        IsScrollBarsExpanded = AppSettings.IsScrollBarsExpanded;
        AppTheme = AppSettings.AppTheme;
        NumberFormatIndex = AppSettings.NumberFormat.NumberDecimalSeparator == "," ? 0 : 1;
        AppCultureIndex = AppSettings.AppCultureLanguage[..2].ToLower() == "nl" ? 0 : 1;
        CurrencyIndex = AppSettings.Currency == "usd" ? 0 : 1;

        CheckPasswordCredentials();
    }

    /// <summary>
    /// Checks if credentials exist in the Windows Credential Locker and sets IsPasswordSet/IsDuressPasswordSet accordingly.
    /// Call this from InitializeFields or when loading the SettingsView.
    /// </summary>
    public void CheckPasswordCredentials()
    {
        var vault = new PasswordVault();

        // Check main password
        try
        {
            var credential = vault.Retrieve("CryptoPortfolioTracker", "Password");
            IsPasswordSet = credential != null;
        }
        catch
        {
            IsPasswordSet = false;
        }

        // Check duress password
        try
        {
            var credential = vault.Retrieve("CryptoPortfolioTracker", "DuressPassword");
            IsDuressPasswordSet = credential != null;
        }
        catch
        {
            IsDuressPasswordSet = false;
        }
    }

    public async Task ChangeAppCultureAsync(int index)
    {
        if (index is < 0 or > 1)
        {
            return;
        }

        AppCultureIndex = index;
        await AppSettings.SetAppCultureLanguageAsync(index == 0 ? "nl" : "en-US");
    }

    //private void SetCulturePreferenceFromIndex(int index)
    //{
    //    string language = index == 0 ? "nl" : "en-US";
    //    AppSettings.AppCultureLanguage = language;
    //}

    private void SetCurrencyFromIndex(int index)
    {
        string currency = index == 0 ? "usd" : "eur";
        AppSettings.Currency = currency;
    }

    private void SetNumberSeparatorsFromIndex(int index)
    {
        var nf = new NumberFormatInfo
        {
            NumberDecimalSeparator = index == 0 ? "," : ".",
            NumberGroupSeparator = index == 0 ? "." : ","
        };
        AppSettings.NumberFormat = nf;
    }

    [RelayCommand]
    public async Task CheckUpdateNow()
    {
        Logger.Information("Checking for updates");
        var appUpdater = new AppUpdater();
        var loc = Localizer.Get();
        var result = await appUpdater.Check(AppConstants.VersionUrl, AppConstants.ProductVersion);

        if (result == AppUpdaterResult.NeedUpdate)
        {
            Logger.Information("Update Available");
            var dlgResult = await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_UpdateChecker_NewVersionTitle"),
                loc.GetLocalizedString("Messages_UpdateChecker_NewVersionMsg"),
                loc.GetLocalizedString("Common_DownloadButton"),
                loc.GetLocalizedString("Common_CancelButton"));

            if (dlgResult == ContentDialogResult.Primary)
            {
                Logger.Information("Downloading update");
                var downloadResult = await appUpdater.DownloadSetupFile();

                if (downloadResult == AppUpdaterResult.DownloadSuccesfull)
                {
                    //*** wait till there is no other dialog box open
                    await App.DialogCompletionTask;
                    Logger.Information("Download Succesfull");
                    var installRequest = await _dialogService.ShowMessageAsync(
                        loc.GetLocalizedString("Messages_UpdateChecker_DownloadSuccesTitle"),
                        loc.GetLocalizedString("Messages_UpdateChecker_DownloadSuccesMsg"),
                        loc.GetLocalizedString("Common_InstallButton"),
                        loc.GetLocalizedString("Common_CancelButton"));

                    if (installRequest == ContentDialogResult.Primary)
                    {
                        Logger.Information("Closing Application and Installing Update");
                        await App.InstallUpdateAsync(appUpdater);
                    }
                }
                else
                {
                    Logger.Warning("Download failed");
                    await _dialogService.ShowMessageAsync(
                        loc.GetLocalizedString("Messages_UpdateChecker_DownloadFailedTitle"),
                        loc.GetLocalizedString("Messages_UpdateChecker_DownloadFailedMsg"),
                        loc.GetLocalizedString("Common_CloseButton"));
                }
            }
        }
        else
        {
            Logger.Information("Application is up-to-date");
            await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_UpdateChecker_UpToDate_Title"),
                loc.GetLocalizedString("Messages_UpdateChecker_UpToDate_Msg"),
                loc.GetLocalizedString("Common_OkButton"));
        }
    }

    [RelayCommand]
    private async Task ChangePassword()
    {
        var vault = new PasswordVault();
        var loc = Localizer.Get();

        if (!IsPasswordSet)
        {
            // No password set yet, allow setting new password directly
            if (string.IsNullOrWhiteSpace(NewPassword))
            {
                await _dialogService.ShowMessageAsync(
                    loc.GetLocalizedString("Messages_Password_New_Required_Title"),
                    loc.GetLocalizedString("Messages_Password_New_Required_Msg"),
                    loc.GetLocalizedString("Common_OkButton"));
                return;
            }

            var newHash = AuthenticationService.HashPassword(NewPassword);
            vault.Add(new PasswordCredential("CryptoPortfolioTracker", "Password", newHash));
            IsPasswordSet = true;
            await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_Password_Set_Title"),
                loc.GetLocalizedString("Messages_Password_Set_Msg"),
                loc.GetLocalizedString("Common_OkButton"));
        }
        else
        {
            // Password exists, require current password
            if (string.IsNullOrWhiteSpace(CurrentPassword) || string.IsNullOrWhiteSpace(NewPassword))
                return;
            var credential = vault.Retrieve("CryptoPortfolioTracker", "Password");
            string storedHash = credential.Password;
            if (AuthenticationService.VerifyPassword(CurrentPassword, storedHash))
            {
                var newHash = AuthenticationService.HashPassword(NewPassword);
                vault.Remove(credential);
                vault.Add(new PasswordCredential("CryptoPortfolioTracker", "Password", newHash));
                await _dialogService.ShowMessageAsync(
                    loc.GetLocalizedString("Messages_Password_Changed_Title"),
                    loc.GetLocalizedString("Messages_Password_Changed_Msg"),
                    loc.GetLocalizedString("Common_OkButton"));
            }
            else
            {
                await _dialogService.ShowMessageAsync(
                    loc.GetLocalizedString("Messages_Password_Incorrect_Title"),
                    loc.GetLocalizedString("Messages_Password_Incorrect_Msg"),
                    loc.GetLocalizedString("Common_OkButton"));
            }
        }

        CurrentPassword = string.Empty;
        NewPassword = string.Empty;
    }

    [RelayCommand]
    private async Task ChangeDuressPassword()
    {
        var loc = Localizer.Get();
        var vault = new PasswordVault();
        if (!IsDuressPasswordSet)
        {
            // No password set yet, allow setting new password directly
            if (string.IsNullOrWhiteSpace(NewDuressPassword))
            {
                await _dialogService.ShowMessageAsync(
                    loc.GetLocalizedString("Messages_duressPassword_New_Required_Title"),
                    loc.GetLocalizedString("Messages_duressPassword_New_Required_Msg"),
                    loc.GetLocalizedString("Common_OkButton"));
                return;
            }

            var newHash = AuthenticationService.HashPassword(NewDuressPassword);
            vault.Add(new PasswordCredential("CryptoPortfolioTracker", "DuressPassword", newHash));
            IsDuressPasswordSet = true;
            await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_duressPassword_Set_Title"),
                loc.GetLocalizedString("Messages_duressPassword_Set_Msg"),
                loc.GetLocalizedString("Common_OkButton"));
        }
        else
        {
            // Password exists, require current password
            if (string.IsNullOrWhiteSpace(CurrentDuressPassword) || string.IsNullOrWhiteSpace(NewDuressPassword))
                return;
            var credential = vault.Retrieve("CryptoPortfolioTracker", "DuressPassword");
            string storedHash = credential.Password;
            if (AuthenticationService.VerifyPassword(CurrentDuressPassword, storedHash))
            {
                var newHash = AuthenticationService.HashPassword(NewDuressPassword);
                vault.Remove(credential);
                vault.Add(new PasswordCredential("CryptoPortfolioTracker", "DuressPassword", newHash));
                await _dialogService.ShowMessageAsync(
                    loc.GetLocalizedString("Messages_duressPassword_Changed_Title"),
                    loc.GetLocalizedString("Messages_duressPassword_Changed_Msg"),
                    loc.GetLocalizedString("Common_OkButton"));
            }
            else
            {
                await _dialogService.ShowMessageAsync(
                    loc.GetLocalizedString("Messages_duressPassword_Incorrect_Title"),
                    loc.GetLocalizedString("Messages_duressPassword_Incorrect_Msg"),
                    loc.GetLocalizedString("Common_OkButton"));
            }
        }

        CurrentDuressPassword = string.Empty;
        NewDuressPassword = string.Empty;
    }
}