using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System.Windows.Threading;

namespace VPNSL.Windows;

// User initiated VK OAuth flow. Tokens are never put on command lines or logs.
internal sealed record KvnVkSession(string Token, DateTimeOffset ExpiresAt);

internal static class KvnVkAccountStore
{
    private static string FilePath => Path.Combine(SettingsStore.DirectoryPath, "vk-account.dpapi");

    public static KvnVkSession? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var protectedBytes = File.ReadAllBytes(FilePath);
            var plain = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
            try
            {
                var session = JsonSerializer.Deserialize<KvnVkSession>(plain);
                if (session is null || string.IsNullOrWhiteSpace(session.Token)
                    || session.ExpiresAt < DateTimeOffset.UtcNow.AddMinutes(2)) return null;
                return session;
            }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
        catch { return null; }
    }

    public static void Save(KvnVkSession session)
    {
        if (string.IsNullOrWhiteSpace(session.Token)) throw new ArgumentException("VK token is empty.");
        Directory.CreateDirectory(SettingsStore.DirectoryPath);
        var plain = JsonSerializer.SerializeToUtf8Bytes(session);
        try
        {
            var protectedBytes = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
            var tmp = FilePath + ".tmp";
            File.WriteAllBytes(tmp, protectedBytes);
            File.Move(tmp, FilePath, true);
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    public static void Clear()
    {
        if (File.Exists(FilePath)) File.Delete(FilePath);
    }
}

internal sealed class KvnVkLoginWindow : Window
{
    // Same VK OAuth application and redirect as the verified VPNSL 1.0.11 Android client.
    private const string AuthorizeUrl =
        "https://oauth.vk.com/authorize?client_id=7793118&display=mobile" +
        "&redirect_uri=https%3A%2F%2Foauth.vk.ru%2Fblank.html" +
        "&response_type=token&scope=1073737727&v=5.199&revoke=1";

    private readonly WebView2 _browser = new();
    private readonly DispatcherTimer _captureTimer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    public KvnVkSession? Session { get; private set; }

    public KvnVkLoginWindow()
    {
        Title = "КВН — вход в VK";
        Width = 650;
        Height = 750;
        MinWidth = 480;
        MinHeight = 550;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var tip = new TextBlock
        {
            Text = "Авторизуйтесь в VK. КВН получит токен для создания VPN-звонка.",
            Margin = new Thickness(12, 12, 12, 8),
            TextWrapping = TextWrapping.Wrap,
        };
        Grid.SetRow(tip, 0);
        grid.Children.Add(tip);

        Grid.SetRow(_browser, 1);
        grid.Children.Add(_browser);
        var cancel = new Button
        {
            Content = "Отмена",
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(12),
            Padding = new Thickness(20, 7, 20, 7),
        };
        cancel.Click += (_, _) => { DialogResult = false; Close(); };
        Grid.SetRow(cancel, 2);
        grid.Children.Add(cancel);
        Content = grid;
        _captureTimer.Tick += async (_, _) => await CaptureCurrentPageAsync();
        Closed += (_, _) => _captureTimer.Stop();
        Loaded += async (_, _) =>
        {
            try
            {
                var dataDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "KVN", "VK-WebView2");
                Directory.CreateDirectory(dataDir);
                var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: dataDir);
                await _browser.EnsureCoreWebView2Async(environment);
                _browser.CoreWebView2.NavigationStarting += (_, e) =>
                {
                    if (TryCapture(e.Uri)) e.Cancel = true;
                };
                _browser.CoreWebView2.SourceChanged += (_, _) => TryCapture(_browser.CoreWebView2.Source);
                _browser.CoreWebView2.NavigationCompleted += async (_, _) => await CaptureCurrentPageAsync();
                _browser.CoreWebView2.Navigate(AuthorizeUrl);
                _captureTimer.Start();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Не удалось запустить окно VK: " + ex.Message,
                    "КВН", MessageBoxButton.OK, MessageBoxImage.Error);
                DialogResult = false;
                Close();
            }
        };
    }

    private async System.Threading.Tasks.Task CaptureCurrentPageAsync()
    {
        if (Session is not null || _browser.CoreWebView2 is null) return;
        // The VK redirect can change only the URL fragment (without a full navigation).
        // Check the actual browser location as well as WebView2's navigation events.
        try
        {
            if (TryCapture(_browser.CoreWebView2.Source)) return;
            var raw = await _browser.CoreWebView2.ExecuteScriptAsync("window.location.href");
            var url = JsonSerializer.Deserialize<string>(raw);
            TryCapture(url);
        }
        catch
        {
            // The navigation may be in progress. Never log URLs containing OAuth tokens.
        }
    }

    private bool TryCapture(string? address)
    {
        if (Session is not null) return true;
        var session = ParseVkOAuthRedirect(address);
        if (session is null) return false;
        Session = session;
        _captureTimer.Stop();
        DialogResult = true;
        Close();
        return true;
    }

    // Only the expected VK OAuth redirect is permitted to provide an access token.
    // The parser must never log or echo a token-bearing URL.
    internal static KvnVkSession? ParseVkOAuthRedirect(string? address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttps
            || uri.Host is not ("oauth.vk.ru" or "oauth.vk.com")
            || !uri.AbsolutePath.Equals("/blank.html", StringComparison.OrdinalIgnoreCase)) return null;

        var parameters = uri.Fragment.TrimStart('#');
        if (string.IsNullOrWhiteSpace(parameters)) parameters = uri.Query.TrimStart('?');
        var entries = parameters.Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .Where(part => part.Length == 2)
            .GroupBy(part => part[0], StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => WebUtility.UrlDecode(group.First()[1]),
                StringComparer.OrdinalIgnoreCase);
        if (!entries.TryGetValue("access_token", out var token)
            || string.IsNullOrWhiteSpace(token)) return null;

        // VK returns expires_in=0 for some long-lived tokens; the Android
        // VPNSL 1.0.11 implementation accepts this value.
        if (!entries.TryGetValue("expires_in", out var expiry) ||
            !long.TryParse(expiry, out var seconds) || seconds < 0) return null;
        var expiresAt = seconds == 0
            ? DateTimeOffset.UtcNow.AddYears(1)
            : DateTimeOffset.UtcNow.AddSeconds(Math.Min(seconds, 2592000L));
        return new KvnVkSession(token, expiresAt);
    }
}
