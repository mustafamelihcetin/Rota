using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rota.Discover;

namespace Rota;

/// <summary>
/// Company logos for Find jobs: the logo a posting names (schema.org hiringOrganization.logo) or else the icon the
/// company's own site declares. Fetched once in the background, kept in the data folder, never sent anywhere.
/// A miss is remembered for a month so a site without an icon is not asked again on every render.
/// </summary>
internal static class Logos
{
    private static readonly string Folder = Path.Combine(State.DataFolder, "logos");
    private static readonly ConcurrentDictionary<string, ImageSource?> Memory = new();
    private static readonly ConcurrentDictionary<string, byte> Pending = new();
    private static readonly SemaphoreSlim Gate = new(4);
    private static readonly HttpClient Http = MakeClient();
    private static int _changed;

    /// <summary>The logo for a job if it is already on disk; otherwise starts fetching it and returns null.</summary>
    public static ImageSource? For(Lead l, AvData data)
    {
        string? source = l.Logo.Length > 0 ? l.Logo : null;
        string? site = null;
        if (source is null)
        {
            var emp = l.EmployerId.Length > 0 ? data.Employers.FirstOrDefault(e => e.Id == l.EmployerId) : null;
            site = emp?.Website is { Length: > 0 } w ? w : SiteByName(l.Company, data);
            if (site is null) return null;
        }
        var key = Text.Hash(source ?? Text.Domain(site!));
        if (Memory.TryGetValue(key, out var img)) return img;

        var file = Path.Combine(Folder, key + ".img");
        var miss = Path.Combine(Folder, key + ".none");
        if (File.Exists(file)) return Memory[key] = Load(file);
        if (File.Exists(miss) && DateTime.Now - File.GetLastWriteTime(miss) < TimeSpan.FromDays(30)) return Memory[key] = null;
        if (Pending.TryAdd(key, 0)) _ = FetchAsync(key, source, site, file, miss);
        return null;
    }

    // Job-board postings name the company but not its site; the watched workplaces often know it.
    private static AvData? _named;
    private static Dictionary<string, string> _sites = [];

    private static string? SiteByName(string company, AvData data)
    {
        if (!ReferenceEquals(_named, data) || _sites.Count == 0)
        {
            _named = data;
            _sites = data.Employers.Where(e => e.Website.Length > 0)
                .GroupBy(e => NameKey(e.Name)).Where(g => g.Key.Length >= 4)
                .ToDictionary(g => g.Key, g => g.First().Website);
        }
        var key = NameKey(company);
        return key.Length >= 4 && _sites.TryGetValue(key, out var site) ? site : null;
    }

    /// <summary>The first two words that name a company ("2m kablo", "teknik aluminyum"), without legal suffixes.</summary>
    private static string NameKey(string name) =>
        string.Join(' ', Text.Fold(name).Split([' ', '.', ',', '-', '&'], StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w is not ("as" or "a" or "s" or "ltd" or "sti" or "san" or "ve" or "tic" or "the")).Take(2));

    private static async Task FetchAsync(string key, string? source, string? site, string file, string miss)
    {
        await Gate.WaitAsync();
        try
        {
            Directory.CreateDirectory(Folder);
            byte[]? bytes = null;
            if (source is not null) bytes = await ImageAt(source);
            else
                foreach (var url in await IconsOf(site!))
                    if ((bytes = await ImageAt(url)) is not null) break;
            if (bytes is null) { await File.WriteAllTextAsync(miss, ""); return; }
            await File.WriteAllBytesAsync(file, bytes);
            Memory.TryRemove(key, out _);
            // Many logos arrive together after a sweep; one repaint for a burst is enough.
            if (Interlocked.Exchange(ref _changed, 1) == 0)
                _ = Task.Delay(400).ContinueWith(_ => { _changed = 0; System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => Finder.Save()); });
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or UnauthorizedAccessException or UriFormatException) { }
        finally { Gate.Release(); Pending.TryRemove(key, out _); }
    }

    /// <summary>Icon links the home page declares, best first (touch icons are large and square), then /favicon.ico.</summary>
    private static async Task<List<string>> IconsOf(string site)
    {
        var root = new Uri(site);
        var list = new List<(string Url, int Rank)>();
        try
        {
            var html = await Http.GetStringAsync(root);
            var doc = Html.Parse(html);
            foreach (var link in doc.QuerySelectorAll("link[rel][href]"))
            {
                var rel = link.GetAttribute("rel")!.ToLowerInvariant();
                if (!rel.Contains("icon")) continue;
                var href = link.GetAttribute("href")!;
                if (href.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) || !Uri.TryCreate(root, href, out var u)) continue;
                var size = int.TryParse((link.GetAttribute("sizes") ?? "").Split('x')[0], out var n) ? n : 0;
                list.Add((u.ToString(), (rel.Contains("apple-touch") ? 1000 : 0) + size));
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
        var urls = list.OrderByDescending(x => x.Rank).Select(x => x.Url).ToList();
        urls.Add(new Uri(root, "/favicon.ico").ToString());
        return urls.Distinct().Take(4).ToList();
    }

    /// <summary>The image at a link when it decodes and is big enough to look sharp in a 44 px tile.</summary>
    private static async Task<byte[]?> ImageAt(string url)
    {
        try
        {
            using var r = await Http.GetAsync(url);
            if (!r.IsSuccessStatusCode || r.Content.Headers.ContentLength > 2_000_000) return null;
            var bytes = await r.Content.ReadAsByteArrayAsync();
            if (bytes.Length is < 100 or > 2_000_000) return null;
            var frame = Largest(BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
            return frame is { PixelWidth: >= 32 } ? bytes : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException) { return null; }
    }

    private static BitmapFrame? Largest(BitmapDecoder d) => d.Frames.OrderByDescending(f => f.PixelWidth).FirstOrDefault();

    private static ImageSource? Load(string file)
    {
        try
        {
            using var s = File.OpenRead(file);
            var f = Largest(BitmapDecoder.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
            f?.Freeze();
            return f;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException) { return null; }
    }

    private static HttpClient MakeClient()
    {
        var h = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = System.Net.DecompressionMethods.All, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
        { Timeout = TimeSpan.FromSeconds(12) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Rota/0.3");
        return h;
    }
}
