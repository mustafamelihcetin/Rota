using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using Rota.Discover;
using Microsoft.Web.WebView2.Core;

namespace Rota;

/// <summary>
/// A real, invisible Edge (WebView2) for sites that turn away plain requests (kariyer.net, Indeed…) or draw their
/// pages with JavaScript. One page at a time; it waits for the page to settle and scrolls once so lazy lists load.
/// </summary>
internal sealed class BrowserFetcher : IFetcher, IDisposable
{
    private readonly SemaphoreSlim _one = new(1, 1);
    private Window? _host;
    private CoreWebView2Controller? _controller;
    private DateTime _last;

    public string? StartError { get; private set; }

    public static bool RuntimeAvailable()
    {
        try { return !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString()); }
        catch (WebView2RuntimeNotFoundException) { return false; }
    }

    private async Task<CoreWebView2> CoreAsync()
    {
        if (_controller is not null) return _controller.CoreWebView2;
        _host = new Window { Width = 1280, Height = 900, ShowInTaskbar = false, WindowStyle = WindowStyle.None, ShowActivated = false };
        var hwnd = new WindowInteropHelper(_host).EnsureHandle(); // a handle without ever showing the window
        var folder = Path.Combine(State.DataFolder, "WebView2");
        var env = await CoreWebView2Environment.CreateAsync(null, folder);
        _controller = await env.CreateCoreWebView2ControllerAsync(hwnd);
        _controller.IsVisible = false;
        _controller.Bounds = new System.Drawing.Rectangle(0, 0, 1280, 900);
        var core = _controller.CoreWebView2;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDefaultScriptDialogsEnabled = false;
        core.NewWindowRequested += (_, e) => e.Handled = true; // no pop-ups
        core.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Light;
        return core;
    }

    public async Task<Page> GetAsync(string url, CancellationToken ct)
    {
        await _one.WaitAsync(ct);
        try
        {
            // A short pause between pages, like a person clicking through.
            var since = DateTime.UtcNow - _last;
            if (since < TimeSpan.FromSeconds(2)) await Task.Delay(TimeSpan.FromSeconds(2) - since, ct);
            return await Application.Current.Dispatcher.InvokeAsync(() => LoadAsync(url, ct)).Task.Unwrap();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            StartError = ex.Message;
            return new Page(url, 0, "", "Tarayıcı: " + Text.Cut(ex.Message, 100));
        }
        finally { _last = DateTime.UtcNow; _one.Release(); }
    }

    private async Task<Page> LoadAsync(string url, CancellationToken ct)
    {
        var core = await CoreAsync();
        var done = new TaskCompletionSource<(bool Ok, int Status)>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnDone(object? s, CoreWebView2NavigationCompletedEventArgs e) => done.TrySetResult((e.IsSuccess, e.HttpStatusCode));
        core.NavigationCompleted += OnDone;
        try
        {
            core.Navigate(url);
            var finished = await Task.WhenAny(done.Task, Task.Delay(TimeSpan.FromSeconds(35), ct));
            if (finished != done.Task) { core.Stop(); return new Page(url, 0, "", "zaman aşımı"); }
            var (ok, status) = done.Task.Result;

            // Let scripts draw the list; wait out a bot check page if one shows.
            await Task.Delay(2500, ct);
            for (var i = 0; i < 6 && (await Script(core, "document.title")).Contains("moment", StringComparison.OrdinalIgnoreCase); i++)
                await Task.Delay(2500, ct);
            await Script(core, "window.scrollTo(0, document.body ? document.body.scrollHeight : 0)");
            await Task.Delay(1200, ct);

            var html = await Script(core, "document.documentElement.outerHTML");
            var final = core.Source;
            if (status == 0) status = ok ? 200 : 0;
            return new Page(final, ok || html.Length > 2000 ? (status is >= 200 and < 400 ? 200 : status) : status, html, ok ? "" : $"HTTP {status}");
        }
        finally { core.NavigationCompleted -= OnDone; }
    }

    private static async Task<string> Script(CoreWebView2 core, string js)
    {
        var json = await core.ExecuteScriptAsync(js);
        try { return JsonSerializer.Deserialize<string>(json) ?? ""; } catch (JsonException) { return ""; }
    }

    public void Dispose()
    {
        _controller?.Close();
        _host?.Close();
    }
}
