namespace CryptoPortfolioTracker.Dialogs
{
    public record RestorePortfolioDialogResult(Portfolio Portfolio, string FileName);
    public record CopyPortfolioDialogResult(string PortfolioName, bool NeedPartialCopy);
    public record AuthenticationDialogResult(string Password, AuthenticationDialogAction Action);
}