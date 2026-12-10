using Newtonsoft.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using Windows.Security.Credentials;

namespace CryptoPortfolioTracker.Services;

public class AuthenticationService
{
    #region Private Fields

    private const int Iterations = 100_000;
    private const int KeySize = 32;
    private const int LockoutMinutes = 15;
    private const int MaxFailedAttempts = 5;
    private const int SaltSize = 16;
    private readonly Settings _appSettings;
    private readonly IDialogService _dialogService;
    private readonly byte[] _keyBytes;

    #endregion Private Fields

    #region Public Constructors

    // 128 bit
    // 256 bit
    public AuthenticationService(byte[] keyBytes, Settings appSettings, IDialogService dialogService)
    {
        _appSettings = appSettings;
        _keyBytes = keyBytes;
        _dialogService = dialogService;
    }

    #endregion Public Constructors

    #region Public Methods

    /// <summary>
    /// Hashes a password using PBKDF2.
    /// </summary>
    public static string HashPassword(string password)
    {
        using var rng = RandomNumberGenerator.Create();
        byte[] salt = new byte[SaltSize];
        rng.GetBytes(salt);

        using var pbkdf2 = new Rfc2898DeriveBytes(password, salt, Iterations, HashAlgorithmName.SHA256);
        byte[] key = pbkdf2.GetBytes(KeySize);

        var hashBytes = new byte[SaltSize + KeySize];
        Buffer.BlockCopy(salt, 0, hashBytes, 0, SaltSize);
        Buffer.BlockCopy(key, 0, hashBytes, SaltSize, KeySize);

        return Convert.ToBase64String(hashBytes);
    }

    public static bool VerifyPassword(string password, string? storedHash)
    {
        if (string.IsNullOrEmpty(storedHash))
            return string.IsNullOrEmpty(password);

        var hashBytes = Convert.FromBase64String(storedHash);
        var salt = new byte[SaltSize];
        Buffer.BlockCopy(hashBytes, 0, salt, 0, SaltSize);

        using var pbkdf2 = new Rfc2898DeriveBytes(password, salt, Iterations, HashAlgorithmName.SHA256);
        byte[] key = pbkdf2.GetBytes(KeySize);

        for (int i = 0; i < KeySize; i++)
        {
            if (hashBytes[i + SaltSize] != key[i])
                return false;
        }
        return true;
    }

    public async Task<bool> AuthenticateUserAsync(Window? splash)
    {
        var loc = Localizer.Get();
        var vault = new PasswordVault();
        var passwordHash = TryGetPasswordHash(vault, "Password");
        var duressPasswordHash = TryGetPasswordHash(vault, "DuressPassword");

        if (string.IsNullOrEmpty(passwordHash) && string.IsNullOrEmpty(duressPasswordHash))
        {
            return true;
        }

        var state = LoadAuthState();
        if (await IsLockedOutAsync(state, loc))
        {
            return false;
        }

        var titleText = loc.GetLocalizedString("Messages_Authentication_Required");

        while (true)
        {
            var result = await _dialogService.ShowAsync<AuthenticationDialog, AuthenticationDialogResult>(titleText);
            if (result is not null && result.Action == AuthenticationDialogAction.ForgotPassword)
            {
                OpenForgotPasswordEmail();
                titleText = loc.GetLocalizedString("Messages_Authentication_Required");
                continue;
            }

            if (result is null || result.Action != AuthenticationDialogAction.Authenticated)
            {
                return false;
            }

            var entered = result.Password ?? string.Empty;
            if (TryAuthenticatePassword(entered, passwordHash, duressPasswordHash, state))
            {
                return true;
            }

            if (entered.StartsWith("RESET-", StringComparison.Ordinal) &&
                await TryResetPasswordAsync(entered[6..], vault, state, loc))
            {
                return true;
            }

            if (await RegisterFailedAttemptAsync(state, loc))
            {
                return false;
            }

            titleText = loc.GetLocalizedString("Messages_Authentication_Failed") +
                $" ({state.FailedAttempts}/{MaxFailedAttempts})";
        }
    }

    private static string? TryGetPasswordHash(PasswordVault vault, string credentialName)
    {
        try
        {
            return vault.Retrieve("CryptoPortfolioTracker", credentialName)?.Password;
        }
        catch
        {
            return null;
        }
    }

    private async Task<bool> IsLockedOutAsync(AuthState state, ILocalizer loc)
    {
        if (!state.LockoutUntil.HasValue)
        {
            return false;
        }

        var now = DateTime.UtcNow;
        if (state.LockoutUntil.Value <= now)
        {
            ResetFailedAttempts(state);
            return false;
        }

        var remaining = state.LockoutUntil.Value - now;
        await _dialogService.ShowMessageAsync(
            loc.GetLocalizedString("Messages_Authentication_Attempts_Title"),
            loc.GetLocalizedString("Messages_Authentication_Attempts_MsgPrefix") +
                $" {remaining.Minutes:D2}:{remaining.Seconds:D2} " +
                loc.GetLocalizedString("Messages_Authentication_Attempts_MsgSuffix"),
            loc.GetLocalizedString("Common_OkButton"));

        return true;
    }

    private static bool TryAuthenticatePassword(string entered, string? passwordHash, string? duressPasswordHash, AuthState state)
    {
        if (!string.IsNullOrEmpty(passwordHash) && VerifyPassword(entered, passwordHash))
        {
            App.IsDuressMode = false;
            ResetFailedAttempts(state);
            return true;
        }

        if (!string.IsNullOrEmpty(duressPasswordHash) && VerifyPassword(entered, duressPasswordHash))
        {
            App.IsDuressMode = true;
            ResetFailedAttempts(state);
            return true;
        }

        return false;
    }

    private async Task<bool> TryResetPasswordAsync(string resetCode, PasswordVault vault, AuthState state, ILocalizer loc)
    {
        if (!await ValidateResetCodeAsync(_appSettings.UserID, resetCode))
        {
            await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_Authentication_InvalidCode_Title"),
                loc.GetLocalizedString("Messages_Authentication_InvalidCode_Msg"),
                loc.GetLocalizedString("Common_OkButton"));
            return false;
        }

        ResetFailedAttempts(state);
        RemoveCredentialIfPresent(vault, "Password");
        RemoveCredentialIfPresent(vault, "DuressPassword");

        await _dialogService.ShowMessageAsync(
            loc.GetLocalizedString("Messages_Authentication_PasswordReset_Title"),
            loc.GetLocalizedString("Messages_Authentication_PasswordReset_Msg"),
            loc.GetLocalizedString("Common_OkButton"));

        return true;
    }

    private static void RemoveCredentialIfPresent(PasswordVault vault, string credentialName)
    {
        try
        {
            var credential = vault.Retrieve("CryptoPortfolioTracker", credentialName);
            vault.Remove(credential);
        }
        catch
        {
            // The credential may not exist.
        }
    }

    private async Task<bool> RegisterFailedAttemptAsync(AuthState state, ILocalizer loc)
    {
        state.FailedAttempts++;

        if (state.FailedAttempts >= MaxFailedAttempts)
        {
            state.LockoutUntil = DateTime.UtcNow.AddMinutes(LockoutMinutes);
            SaveAuthState(state);

            await _dialogService.ShowMessageAsync(
                loc.GetLocalizedString("Messages_Authentication_Attempts_Title"),
                loc.GetLocalizedString("Messages_Authentication_Attempts_MsgPrefix1") +
                    $" {LockoutMinutes} " +
                    loc.GetLocalizedString("Messages_Authentication_Attempts_MsgSuffix"),
                loc.GetLocalizedString("Common_OkButton"));

            return true;
        }

        SaveAuthState(state);
        return false;
    }

    private static void ResetFailedAttempts(AuthState state)
    {
        state.FailedAttempts = 0;
        state.LockoutUntil = null;
        SaveAuthState(state);
    }

    public async Task<string> GenerateResetCodeAsync(string userId)
    {
        var networkTime = await GetNetworkUtcTimeAsync();
        var utcNow = networkTime ?? DateTime.UtcNow;
        var timeWindow = utcNow.ToString("yyyyMMddHH");
        var data = $"{userId}:{timeWindow}:{System.Text.Encoding.UTF8.GetString(_keyBytes)}";
        return SHA256(data).Substring(0, 8).ToUpper();
    }

    public async Task<bool> ValidateResetCodeAsync(string userId, string code)
    {
        var networkTime = await GetNetworkUtcTimeAsync();
        var utcNow = networkTime ?? DateTime.UtcNow;
        foreach (var offset in new[] { 0, -1 })
        {
            var timeWindow = utcNow.AddHours(offset).ToString("yyyyMMddHH");
            var data = $"{userId}:{timeWindow}:{System.Text.Encoding.UTF8.GetString(_keyBytes)}";
            var expected = SHA256(data).Substring(0, 8).ToUpper();
            if (expected == code) return true;
        }
        return false;
    }

    #endregion Public Methods

    #region Private Methods

    private static async Task<DateTime?> GetNetworkUtcTimeAsync()
    {
        try
        {
            const string ntpServer = "pool.ntp.org";
            var ntpData = new byte[48];
            ntpData[0] = 0x1B;
            using var udpClient = new UdpClient();
            udpClient.Connect(ntpServer, 123);
            await udpClient.SendAsync(ntpData, ntpData.Length);
            var result = await udpClient.ReceiveAsync();
            ntpData = result.Buffer;

            const byte serverReplyTime = 40;
            ulong intPart = (ulong)ntpData[serverReplyTime] << 24 |
                            (ulong)ntpData[serverReplyTime + 1] << 16 |
                            (ulong)ntpData[serverReplyTime + 2] << 8 |
                            (ulong)ntpData[serverReplyTime + 3];
            ulong fractPart = (ulong)ntpData[serverReplyTime + 4] << 24 |
                              (ulong)ntpData[serverReplyTime + 5] << 16 |
                              (ulong)ntpData[serverReplyTime + 6] << 8 |
                              (ulong)ntpData[serverReplyTime + 7];

            var milliseconds = (intPart * 1000) + ((fractPart * 1000) / 0x100000000L);
            // Create epoch as UTC so AddMilliseconds yields a UTC DateTime (avoid Unspecified -> ToUniversalTime conversion issues)
            var networkDateTime = new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds((long)milliseconds);
            return networkDateTime;
        }
        catch
        {
            return null;
        }
    }

    private static AuthState LoadAuthState()
    {
        try
        {
            if (File.Exists(AppConstants.AuthStateFile))
            {
                var json = File.ReadAllText(AppConstants.AuthStateFile);
                return JsonConvert.DeserializeObject<AuthState>(json) ?? new AuthState();
            }
        }
        catch
        {
            // If there's an error reading or deserializing, do nothing.
        }
        return new AuthState();
    }

    private static void SaveAuthState(AuthState state)
    {
        try
        {
            var json = JsonConvert.SerializeObject(state);
            File.WriteAllText(AppConstants.AuthStateFile, json);
        }
        catch
        {
            // If there's an error writing or serializing, do nothing.
        }
    }

    private static string SHA256(string input)
    {
        using (var sha = System.Security.Cryptography.SHA256.Create())
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(input);
            var hash = sha.ComputeHash(bytes);
            return BitConverter.ToString(hash).Replace("-", "");
        }
    }

    private void OpenForgotPasswordEmail()
    {
        var isDutch = _appSettings.AppCultureLanguage.StartsWith("nl", StringComparison.OrdinalIgnoreCase);
        var subject = Uri.EscapeDataString("App Access Help");
        var body = isDutch
            ? $"Hallo,\n\nIk heb wat hulp nodig met mijn app.\n\nUser ID: {_appSettings.UserID}\nCPT Versie: {AppConstants.ProductVersion}\n\nGeef mij een tijdelijke code zodat ik weer toegang krijg.\n\nMet vriendelijke groet,\nUw dankbare CPT gebruiker"
            : $"Hello,\n\nI need some help with the app.\n\nUser ID: {_appSettings.UserID}\nCPT Version: {AppConstants.ProductVersion}\n\nPlease provide me with a temporary code to get access again.\n\nBest regards,\nYour grateful CPT user";
        var mailto = $"mailto:mk_osft@hotmail.com?subject={subject}&body={Uri.EscapeDataString(body)}";

        Process.Start(new ProcessStartInfo(mailto) { UseShellExecute = true });
    }

    #endregion Private Methods
}