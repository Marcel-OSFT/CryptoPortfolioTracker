using CommunityToolkit.Mvvm.Messaging;
using CryptoPortfolioTracker.Reporting.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Task = System.Threading.Tasks.Task;

namespace CryptoPortfolioTracker;

public partial class App : Application
{
    #region Public Fields

    public static readonly SemaphoreSlim UpdateSemaphore = new(1, 1);

    #endregion Public Fields

    #region Private Fields

    private const string MutexName = "MyUniqueWinUIMutex";
    private static readonly TaskCompletionSource<bool>? dialogCompletionSource = new();
    private static readonly byte[] keyBytes = [77, 121, 83, 117, 112, 101, 114, 83, 101, 99, 114, 101, 116, 75, 101, 121, 49, 50, 51];
    private static ILogger? Logger;
    private IDialogService _dialogService;
    private Mutex? _mutex;

    #endregion Private Fields

    #region Public Properties

    public static IServiceProvider Container { get; private set; }
    public static App Current { get; private set; }

    public static Task DialogCompletionTask => dialogCompletionSource?.Task ?? Task.CompletedTask;

    public static bool IsDuressMode { get; set; } = false;

    public static ILocalizer? Localizer { get; private set; }
    public static Window? Splash { get; set; }
    public static MainWindow? Window { get; private set; }

    #endregion Public Properties

    #region Private Properties

    private static Settings AppSettings { get; set; }

    #endregion Private Properties

    #region Public Constructors

    public App()
    {
        Current = this;
        InitializeComponent();
        this.UnhandledException += OnUnhandledException;

        AppConstants.GetAppEnvironmentals();
        Container = RegisterServices();
    }

    #endregion Public Constructors

    #region Public Methods

    public async void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        // Log the exception details (optional)
        Logger?.Error($"Unhandled exception: {e.Message}");
        Logger?.Error(e.Exception.ToString());

        // Prevent the application from crashing
        e.Handled = true;

        // Show a user-friendly message
        _ = await _dialogService.ShowMessageAsync("An error occurred", e.Message);
    }

    #endregion Public Methods

    #region Protected Methods

    protected override async void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        await AppConstants.GetCryptoAddressesForDonationDialog();
        Splash = new SplashScreen();
        Splash.Activate();
        await Task.Delay(1000);

        AppSettings = Container.GetRequiredService<Settings>();
        // initialize the dialogService and set its XamlRoot to the splash screen's XamlRoot
        _dialogService = Container.GetRequiredService<IDialogService>();
        _dialogService.XamlRoot = Splash.Content.XamlRoot;

        if (!await EnsureSingleInstanceAsync()) return;
        InitializeLogger();
        await InitializeLocalizer();

        await MoveUserPreferencesToSettingsIfNeeded();

        var authService = Container.GetRequiredService<AuthenticationService>();
        //******* var code = await authService.GenerateResetCodeAsync(_settings.UserId); //***** TESTING PURPOSES ONLY *****
        bool authenticated = await authService.AuthenticateUserAsync(Splash);
        if (!authenticated)
        {
            Current.Exit();
            return;
        }

        // Start exchange-rate refresh as early as possible so the main page can display current data immediately.
        var exchangeRateService = Container.GetRequiredService<IExchangeRateService>();
        await exchangeRateService.CopyExchangeRatesMarketChartIfNeeded();
        await exchangeRateService.RefreshAsync();

        var scheduledTaskService = new ScheduledTaskService( AppConstants.ScheduledTaskName, AppConstants.ScheduledTaskExe, "02:00", "Daily price update for the Market Charts", key => Localizer?.GetLocalizedString(key) ?? key );
        await scheduledTaskService.SetupScheduledTaskAsync(Splash);

        await Container.GetService<PortfolioService>().InitializeAsync();

        var iconCacheService = new IconCacheService(AppConstants.IconsPath, Container.GetService<PortfolioService>(), Logger);
        await iconCacheService.CacheLibraryIconsAsync();

        Window = Container.GetService<MainWindow>();
        Window?.Activate();
    }

    #endregion Protected Methods

    #region Private Methods

    private static async Task InitializeLocalizer()
    {
        var stringsFolderPath = Path.Combine(AppContext.BaseDirectory, "Strings");

        Localizer = await new LocalizerBuilder()
            .AddStringResourcesFolderForLanguageDictionaries(stringsFolderPath)
            .Build();

        var culture = AppSettings.AppCultureLanguage;
        Logger?.Information("Setting Language to {0}", culture);

        try
        {
            await Localizer.SetLanguage(culture);
            Logger?.Information("Language set successfully.");
        }
        catch (Exception ex)
        {
            Logger?.Error(ex, "Failed to set language.");
        }
    }

    private static void InitializeLogger()
    {
#if DEBUG
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
                .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Information)
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore", Serilog.Events.LogEventLevel.Debug)
                .Enrich.FromLogContext()
            .WriteTo.Debug(outputTemplate: "{Timestamp:dd-MM-yyyy HH:mm:ss} [{Level:u3}]  {SourceContext:lj}  {Message:lj}{NewLine}{Exception}")
            .WriteTo.File(AppConstants.AppDataPath + "\\log.txt",
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: 3,
                    outputTemplate: "{Timestamp:dd-MM-yyyy HH:mm:ss} [{Level:u3}]  {SourceContext:lj}  {Message:lj}{NewLine}{Exception}")
            //.MinimumLevel.Is(Serilog.Events.LogEventLevel.Verbose)
            .CreateLogger();
#else

        Log.Logger = new LoggerConfiguration()
                    .WriteTo.File(AppConstants.AppDataPath + "\\log.txt",
                        rollingInterval: RollingInterval.Day,
                        retainedFileCountLimit: 3,
                        outputTemplate: "{Timestamp:dd-MM-yyyy HH:mm:ss} [{Level:u3}]  {SourceContext:lj}  {Message:lj}{NewLine}{Exception}")
                .CreateLogger();
#endif
        Logger = Log.Logger.ForContext(Constants.SourceContextPropertyName, typeof(App).Name.PadRight(22));
        Logger.Information("------------------------------------");
        Logger.Information("Started Crypto Portfolio Tracker {0}", AppConstants.ProductVersion);
    }

    private static async Task MoveUserPreferencesToSettingsIfNeeded()
    {
        if (File.Exists(AppConstants.AppDataPath + "\\prefs.xml"))
        {
            var prefService = Container.GetService<PreferencesService>();
            if (prefService != null)
            {
                prefService.LoadUserPreferencesFromXml();
                await prefService.AssignUserPreferencesToSettingsAsync();
            }
        }
    }

    private static  ServiceProvider RegisterServices()
    {
        var services = new ServiceCollection();

        services.AddScoped<AccountsView>();
        services.AddScoped<AccountsViewModel>();
        services.AddScoped<AdminView>();
        services.AddScoped<AdminViewModel>();
        services.AddScoped<AssetsView>();
        services.AddScoped<AssetsViewModel>();
        services.AddScoped<BaseViewModel>();
        services.AddScoped<CoinLibraryView>();
        services.AddScoped<CoinLibraryViewModel>();
        services.AddScoped<DashboardView>();
        services.AddScoped<DashboardViewModel>();
        services.AddScoped<MainPage>();
        services.AddScoped<MainWindow>();
        services.AddScoped<NarrativesView>();
        services.AddScoped<NarrativesViewModel>();
        services.AddScoped<PortfolioService>();
        services.AddScoped<PriceLevelsView>();
        services.AddScoped<PriceLevelsViewModel>();
        services.AddScoped<SettingsView>();
        services.AddScoped<SettingsViewModel>();
        services.AddScoped<SwitchPortfolioView>();
        services.AddScoped<SwitchPortfolioViewModel>();
        services.AddScoped<TransactionFactory>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IAssetService, AssetService>();
        services.AddScoped<ICapitalFlowService, CapitalFlowService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IGraphUpdateService, GraphUpdateService>();
        services.AddScoped<ILibraryService, LibraryService>();
        services.AddScoped<INarrativeService, NarrativeService>();
        services.AddScoped<IPriceLevelService, PriceLevelService>();
        services.AddScoped<IPriceUpdateService, PriceUpdateService>();
        services.AddScoped<ITransactionService, TransactionService>();

        services.AddSingleton<AuthenticationService>(sp => new AuthenticationService(keyBytes, sp.GetRequiredService<Settings>(), sp.GetRequiredService<IDialogService>()));
        services.AddSingleton<IAppConstants, AppConstantsProvider>();
        services.AddSingleton<IAppState, AppState>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<IExchangeRateService, ExchangeRateService>();
        services.AddSingleton<IGraphService, GraphService>();
        services.AddSingleton<IIndicatorService, IndicatorService>();
        services.AddSingleton<IMessenger, WeakReferenceMessenger>();
        services.AddSingleton<IMigrationService, MigrationService>();
        services.AddSingleton<IPortfolioContextFactory, PortfolioContextFactory>();
        services.AddSingleton<IPreferenceStore, FilePreferenceStore>();
        services.AddSingleton<IQuestPdfService, QuestPdfService>();
        services.AddSingleton<IUpdateContextFactory, UpdateContextFactory>();
        services.AddSingleton<PreferencesService>();
        services.AddSingleton<Settings>();

        services.AddTransient<TransactionDialog>();

        // Register the DbContext with a dummy connection string to satisfy the DI requirements
        services.AddDbContext<PortfolioContext>(options => { options.UseSqlite("Data Source=:memory:"); });
        services.AddDbContext<UpdateContext>(options => { options.UseSqlite("Data Source=:memory:"); });
#pragma warning disable S125
        //*** Keep for migration reasons
        //*** services.AddDbContext<PortfolioContext>(options => options.UseSqlite("Data Source=|DataDirectory|" + AppConstants.DbName));
#pragma warning restore S125

        return services.BuildServiceProvider();
    }

    private async Task<bool> EnsureSingleInstanceAsync()
    {
        try
        {
            _mutex = new Mutex(false, MutexName, out bool createdNew);

            if (!createdNew && !AdminCheck.IsRunAsAdmin())
            {
                await _dialogService.ShowMessageAsync("Error", "Another instance of the application is already running. Please close the other instance before starting a new one.");
                _mutex.Close();
                _mutex = null;
                Application.Current.Exit();
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            await _dialogService.ShowMessageAsync("Error", $"Failed to check for single instance: {ex.Message}");

            return false;
        }
    }

    public static async Task StopUpdateServicesAsync()
    {
        var priceUpdateService = Container.GetRequiredService<IPriceUpdateService>();
        var graphUpdateService = Container.GetRequiredService<IGraphUpdateService>();

        await Task.WhenAll(priceUpdateService.StopAsync(), graphUpdateService.StopAsync());
    }

    public static async Task ShutdownAsync()
    {
        await StopUpdateServicesAsync();
        Current.Exit();
    }

    public static async Task InstallUpdateAsync(AppUpdater updater)
    {
        await StopUpdateServicesAsync();
        updater.ExecuteSetupFile();
        Current.Exit();
    }








    #endregion Private Methods
}