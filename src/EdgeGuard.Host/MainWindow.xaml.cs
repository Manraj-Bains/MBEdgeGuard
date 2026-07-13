using System.IO;
using System.Text.Json;
using System.Windows;
using EdgeGuard.Host.Bridge;
using EdgeGuard.Host.Logging;
using EdgeGuard.Host.Protocol;
using Microsoft.Web.WebView2.Core;

namespace EdgeGuard.Host;

public partial class MainWindow : Window
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly JsonlLogger _logger = new();
    private ConnectionManager? _connectionManager;
    private bool _webViewReady;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _connectionManager = new ConnectionManager(Dispatcher, _logger);
        _connectionManager.UiMessage += OnUiMessage;
        _connectionManager.SessionEvent += OnSessionEvent;
        _connectionManager.Start();

        try
        {
            var userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MBEdgeGuard",
                "WebView2");
            Directory.CreateDirectory(userDataFolder);

            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: userDataFolder);
            await WebView.EnsureCoreWebView2Async(env);

            WebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            WebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
            WebView.CoreWebView2.Settings.AreDevToolsEnabled = IsDevelopmentMode();
            WebView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;

            await NavigateToUiAsync();

            WebView.Visibility = Visibility.Visible;
            FallbackPanel.Visibility = Visibility.Collapsed;
            _webViewReady = true;
            _logger.Log("webview.ready");
        }
        catch (Exception ex)
        {
            _logger.Log("webview.failed", new { error = ex.Message });
            FallbackTitle.Text = "WebView2 could not start";
            FallbackDetail.Text =
                "Install the Microsoft Edge WebView2 Runtime from Microsoft, then restart MB EdgeGuard.\n\n" +
                $"Details: {ex.Message}";
            FallbackPanel.Visibility = Visibility.Visible;
            WebView.Visibility = Visibility.Collapsed;
        }
    }

    private async Task NavigateToUiAsync()
    {
        if (IsDevelopmentMode())
        {
            WebView.CoreWebView2.Navigate("http://localhost:5173/");
            return;
        }

        var uiRoot = ResolveUiRoot();
        if (uiRoot is null)
        {
            throw new DirectoryNotFoundException(
                "UI assets were not found. Run npm run build, or start with EDGEGUARD_DEV=1 and Vite.");
        }

        WebView.CoreWebView2.SetVirtualHostNameToFolderMapping(
            "app.mbedgeguard.local",
            uiRoot,
            CoreWebView2HostResourceAccessKind.Allow);

        WebView.CoreWebView2.Navigate("https://app.mbedgeguard.local/index.html");
        await Task.CompletedTask;
    }

    private static string? ResolveUiRoot()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "ui"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "EdgeGuard.UI", "dist")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "EdgeGuard.UI", "dist"))
        };

        foreach (var path in candidates)
        {
            if (File.Exists(Path.Combine(path, "index.html")))
            {
                return path;
            }
        }

        return null;
    }

    private static bool IsDevelopmentMode()
    {
        var flag = Environment.GetEnvironmentVariable("EDGEGUARD_DEV");
        return string.Equals(flag, "1", StringComparison.OrdinalIgnoreCase)
               || string.Equals(flag, "true", StringComparison.OrdinalIgnoreCase);
    }

    private void OnUiMessage(HostToUiEnvelope envelope)
    {
        if (!_webViewReady || WebView.CoreWebView2 is null)
        {
            return;
        }

        try
        {
            var json = _connectionManager!.SerializeEnvelope(envelope);
            WebView.CoreWebView2.PostWebMessageAsJson(json);
        }
        catch (Exception ex)
        {
            _logger.Log("webview.post_failed", new { error = ex.Message });
        }
    }

    private void OnSessionEvent(string type, string message)
    {
        if (!_webViewReady || WebView.CoreWebView2 is null)
        {
            return;
        }

        try
        {
            var envelope = new HostToUiEnvelope
            {
                Kind = "session",
                EffectiveConnectionState = _connectionManager?.StateTracker.CurrentState switch
                {
                    State.EffectiveConnectionState.Live => "live",
                    State.EffectiveConnectionState.Stale => "stale",
                    _ => "offline"
                },
                ReceivedAtUtc = DateTimeOffset.UtcNow,
                StaleThresholdMs = _connectionManager?.StateTracker.StaleThresholdMs
                    ?? ProtocolConstants.DefaultStaleThresholdMs,
                Payload = new { type, message }
            };
            var json = _connectionManager!.SerializeEnvelope(envelope);
            WebView.CoreWebView2.PostWebMessageAsJson(json);
        }
        catch (Exception ex)
        {
            _logger.Log("webview.session_post_failed", new { error = ex.Message });
        }
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            var raw = e.TryGetWebMessageAsString() ?? e.WebMessageAsJson;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return;
            }

            // Accept either a raw JSON string or a JSON-encoded string value.
            if (raw.StartsWith('"'))
            {
                raw = JsonSerializer.Deserialize<string>(raw) ?? raw;
            }

            var settings = JsonSerializer.Deserialize<UiSettingsMessage>(raw, JsonOptions);
            if (settings is null || !string.Equals(settings.Type, "settings", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _connectionManager?.ApplySettings(settings);
        }
        catch (Exception ex)
        {
            _logger.Log("webview.message_rejected", new { error = ex.Message });
        }
    }

    private async void OnClosed(object? sender, EventArgs e)
    {
        if (_connectionManager is not null)
        {
            await _connectionManager.DisposeAsync();
        }

        _logger.Dispose();
    }
}
