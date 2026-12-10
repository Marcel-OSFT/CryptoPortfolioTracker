using CommunityToolkit.Mvvm.Messaging;
using LanguageExt.Common;
using System.Collections.ObjectModel;

namespace CryptoPortfolioTracker.ViewModels
{
    public partial class SwitchPortfolioViewModel : BaseViewModel
    {
        public PortfolioService _portfolioService { get; private set; }
        public Settings AppSettings => base._appSettings; // expose AppSettings publicly so that it can be used in dialogs called by this ViewModel
        [ObservableProperty] public partial string ExplainerText { get; set; }
        public bool IsInitialPortfolioLoaded { get; }
        [ObservableProperty] public partial ObservableCollection<Portfolio> ListPortfolios { get; set; } = new();

        [ObservableProperty] public partial Portfolio SelectedPortfolio { get; set; }

        [ObservableProperty] public partial string ViewTitle { get; set; }

        public SwitchPortfolioViewModel(PortfolioService portfolioService, Settings appSettings, IDialogService dialogService, IMessenger messenger) : base(appSettings, dialogService, messenger)
        {
            Logger = Log.Logger.ForContext(Constants.SourceContextPropertyName, typeof(AccountsViewModel).Name.PadRight(22));
            _portfolioService = portfolioService;
            SelectedPortfolio = _portfolioService.CurrentPortfolio;
            IsInitialPortfolioLoaded = _portfolioService.IsInitialPortfolioLoaded;
            ExplainerText = loc.GetLocalizedString("SwitchPortfolio_Explainer");
            ViewTitle = loc.GetLocalizedString("SwitchPortfolio_Title");
        }

        public Task InitializeAsync() => PopulatePortfoliosList();

        public async Task<Result<bool>> SwitchPortfolioAsync(Portfolio newValue)
        {
            //*** Pause update services and wait till they finsihed their update cycle
            //*** before switching the context
            await _portfolioService.PauseUpdateServices();

            //*** Update Services are paused and not updating
            //*** Switch the database context
            var switchResult = await _portfolioService.SwitchPortfolio(newValue);
            return switchResult.Match(
                Succ: succ =>
                {
                    //*** Resume update services
                    SelectedPortfolio = newValue;
                    _portfolioService.ResumeUpdateServices();
                    return new Result<bool>(true);
                },
                Fail: err =>
                {
                    //*** Resume update services
                    //selectedPortfolio remains the same
                    _portfolioService.ResumeUpdateServices();
                    return new Result<bool>(err);
                });
        }

        private async Task PopulatePortfoliosList()
        {
            ListPortfolios = new ObservableCollection<Portfolio>(await _portfolioService.GetPortfolios());
        }
    }
}