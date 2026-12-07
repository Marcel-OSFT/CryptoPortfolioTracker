namespace CryptoPortfolioTracker.Dialogs
{
    public partial class BaseDialog : ContentDialog
    {
        protected readonly ILocalizer loc = Localizer.Get();

        public BaseDialog()
        {
        }
    }
}