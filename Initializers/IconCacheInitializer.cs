namespace CryptoPortfolioTracker.Initializers;

public class IconCacheService
{
    private readonly string _iconsFolderPath;
    private readonly PortfolioService _portfolioService;
    private readonly ILogger _logger;

    public IconCacheService(string iconsFolderPath, PortfolioService portfolioService, ILogger logger)
    {
        _iconsFolderPath = iconsFolderPath;
        _portfolioService = portfolioService;
        _logger = logger;
    }

    public async Task CacheLibraryIconsAsync()
    {
        PrepareIconsFolder();

        var coins = _portfolioService.Context?.Coins
            .Where(coin => !string.IsNullOrEmpty(coin.ImageUri))
            .ToList();

        if (coins is null)
        {
            return;
        }

        await Task.WhenAll(coins.Select(coin => CacheCoinIconAsync(coin.ImageUri, coin.Name)));
    }

    private void PrepareIconsFolder()
    {
        Directory.CreateDirectory(_iconsFolderPath);

        foreach (var file in Directory.GetFiles(_iconsFolderPath))
        {
            File.Delete(file);
        }
    }

    private async Task CacheCoinIconAsync(string imageUri, string coinName)
    {
        var fileName = Path.GetFileName(imageUri.Split('?')[0]);
        if (fileName == "QuestionMarkBlue.png")
        {
            return;
        }

        var iconPath = Path.Combine(_iconsFolderPath, fileName);
        if (!File.Exists(iconPath) && !await RetrieveCoinIconAsync(imageUri, iconPath))
        {
            _logger?.Warning("Failed to cache icon for {0}", coinName);
        }
    }

    private static async Task<bool> RetrieveCoinIconAsync(string imageUri, string iconPath)
    {
        using var httpClient = new HttpClient();
        try
        {
            var response = await httpClient.GetAsync(imageUri);
            if (!response.IsSuccessStatusCode) return false;
            await using var fs = new FileStream(iconPath, FileMode.Create);
            await response.Content.CopyToAsync(fs);
            return true;
        }
        catch
        {
            return false;
        }
    }
}