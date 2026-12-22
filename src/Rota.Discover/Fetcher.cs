using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Rota.Discover;

public sealed record Page(string Url, int Status, string Html, string Error)
{
    public bool Ok => Status is >= 200 and < 300 && Html.Length > 0;
    /// <summary>Blocked by a bot wall (Cloudflare and the like): worth retrying in the real browser.</summary>
    public bool Blocked => Status is 403 or 429 or 503
        || (Status == 0 && !HttpFetcher.IsDeadDomain(Error) && Error != "zaman aşımı") // broken TLS / old servers: a browser often copes
        || (Ok && Html.Length < 20000 && (Html.Contains("cf-chl") || Html.Contains("challenge-platform") || Html.Contains("Just a moment")));
}

public interface IFetcher
{
    Task<Page> GetAsync(string url, CancellationToken ct);
}

/// <summary>
/// Plain HTTP with a desktop browser's headers. Polite: one request at a time per host with a pause between
/// them. Handles Turkish code pages, oversized pages, timeouts and one retry.
/// </summary>
public sealed partial class HttpFetcher : IFetcher, IDisposable
{
    public const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";
    private const int MaxBytes = 3_000_000;
    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new();
    private readonly ConcurrentDictionary<string, DateTime> _last = new();
    private readonly TimeSpan _gap;

    static HttpFetcher() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public HttpFetcher(TimeSpan? gap = null)
    {
        _gap = gap ?? TimeSpan.FromMilliseconds(1200);
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 8,
            UseCookies = true,
            CookieContainer = new CookieContainer(),
            ConnectTimeout = TimeSpan.FromSeconds(12),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            // Many small Turkish company sites have expired or mis-chained certificates. We only read public pages.
            SslOptions = { RemoteCertificateValidationCallback = (_, _, _, _) => true },
        };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
    }

    public async Task<Page> GetAsync(string url, CancellationToken ct)
    {
        var host = Text.Host(url);
        var gate = _gates.GetOrAdd(host, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            if (_last.TryGetValue(host, out var last) && DateTime.UtcNow - last < _gap) await Task.Delay(_gap - (DateTime.UtcNow - last), ct);
            var page = await Once(url, ct);
            // Some firewalls reject a browser-like header set they do not fully believe; a bare request often passes.
            if (page.Status is 403 or 406 && !ct.IsCancellationRequested) { var bare = await Once(url, ct, bare: true); if (bare.Ok) page = bare; }
            if (page.Status == 429 && !ct.IsCancellationRequested) { await Task.Delay(TimeSpan.FromSeconds(8), ct); page = await Once(url, ct); }
            if (!page.Ok && page.Status is 0 or >= 500 && !ct.IsCancellationRequested)
            {
                await Task.Delay(1500, ct);
                page = await Once(url, ct);
                // An https site that will not talk: try plain http once (common on small company sites).
                if (page.Status == 0 && url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    page = await Once("http://" + url[8..], ct);
            }
            return page;
        }
        finally { _last[host] = DateTime.UtcNow; gate.Release(); }
    }

    private async Task<Page> Once(string url, CancellationToken ct, bool bare = false)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (!bare)
            {
                req.Headers.Accept.ParseAdd("text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,*/*;q=0.8");
                req.Headers.AcceptLanguage.ParseAdd("tr-TR,tr;q=0.9,en-US;q=0.8,en;q=0.7");
            }
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            var final = resp.RequestMessage?.RequestUri?.ToString() ?? url;
            var type = resp.Content.Headers.ContentType?.MediaType ?? "text/html";
            if (!type.Contains("html") && !type.Contains("xml") && !type.Contains("text")) return new Page(final, (int)resp.StatusCode, "", $"HTML değil ({type})");
            await using var s = await resp.Content.ReadAsStreamAsync(ct);
            using var ms = new MemoryStream();
            var buf = new byte[81920];
            int n;
            while ((n = await s.ReadAsync(buf, ct)) > 0 && ms.Length < MaxBytes) ms.Write(buf, 0, n);
            var bytes = ms.ToArray();
            var html = Decode(bytes, resp.Content.Headers.ContentType?.CharSet);
            return new Page(final, (int)resp.StatusCode, html, resp.IsSuccessStatusCode ? "" : $"HTTP {(int)resp.StatusCode}");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new Page(url, 0, "", "zaman aşımı"); }
        catch (HttpRequestException ex) { return new Page(url, 0, "", Short(ex)); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UriFormatException) { return new Page(url, 0, "", Short(ex)); }
    }

    /// <summary>"No such host": the name does not resolve any more (Turkish and English Windows messages).</summary>
    public static bool IsDeadDomain(string error) =>
        error.Contains("Bilinen böyle bir ana bilgisayar yok") || error.Contains("No such host") || error.Contains("Name or service not known");

    private static string Short(Exception ex) => Text.Cut((ex.InnerException ?? ex).Message, 120);

    public static string Decode(byte[] bytes, string? charset)
    {
        Encoding enc = Encoding.UTF8;
        if (string.IsNullOrWhiteSpace(charset))
        {
            var head = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 4096));
            var m = MetaCharset().Match(head);
            if (m.Success) charset = m.Groups[1].Value;
        }
        if (!string.IsNullOrWhiteSpace(charset))
            try { enc = Encoding.GetEncoding(charset.Trim('"', '\'', ' ')); } catch (ArgumentException) { }
        return enc.GetString(bytes);
    }

    [GeneratedRegex(@"charset\s*=\s*[""']?([A-Za-z0-9_\-]+)", RegexOptions.IgnoreCase)] private static partial Regex MetaCharset();

    public void Dispose() => _http.Dispose();
}

/// <summary>Uses HTTP first and, when a site blocks plain requests, the real browser (if the app gave one).</summary>
public sealed class SmartFetcher(IFetcher http, IFetcher? browser) : IFetcher
{
    public bool HasBrowser => browser is not null;

    public async Task<Page> GetAsync(string url, CancellationToken ct)
    {
        var p = await http.GetAsync(url, ct);
        if (p.Blocked && browser is not null) return await browser.GetAsync(url, ct);
        return p;
    }

    public Task<Page> BrowserAsync(string url, CancellationToken ct) => browser is not null ? browser.GetAsync(url, ct) : http.GetAsync(url, ct);
}
