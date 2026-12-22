using System.Text.Json;

namespace Rota.Core;

/// <summary>A job another app on this PC thinks the user may want. Becomes a Saved application when accepted.</summary>
public sealed class Suggestion
{
    public string Id { get; set; } = "";
    public string Company { get; set; } = "";
    public string Role { get; set; } = "";
    public string Location { get; set; } = "";
    public string Url { get; set; } = "";
    public string Posting { get; set; } = "";
    public string Source { get; set; } = "";
    public bool Remote { get; set; }
    public int? Score { get; set; }
    public int? Fit { get; set; }
    public string Note { get; set; } = "";
    public DateOnly? Posted { get; set; }

    public JobApplication ToApplication(string from) => new()
    {
        Company = Company,
        Role = Role,
        Location = Location,
        Url = Url,
        Posting = Posting,
        WorkMode = Remote ? WorkMode.Remote : WorkMode.Unknown,
        Source = Source switch
        {
            "kariyer.net" => Rota.Core.Source.KariyerNet,
            "LinkedIn" => Rota.Core.Source.LinkedIn,
            "Şirket sitesi" or "Company site" => Rota.Core.Source.CompanySite,
            _ => Rota.Core.Source.Other,
        },
        Stage = Stage.Saved,
        Notes = from.Length > 0 ? $"{from}: {Source}" : Source,
        Fit = Fit,
    };
}

/// <summary>An app that feeds suggestions to Rota (one folder under providers\).</summary>
public sealed class Provider
{
    public string Folder { get; init; } = "";
    public string Name { get; set; } = "";
    /// <summary>Program that opens the provider; optional.</summary>
    public string Launch { get; set; } = "";
    /// <summary>Arguments that make it search now without a window; optional.</summary>
    public string ScanArgs { get; set; } = "";
    public DateTime? Updated { get; set; }
    public List<Suggestion> Items { get; set; } = [];
    public HashSet<string> Saved { get; set; } = [];
    public HashSet<string> Dismissed { get; set; } = [];

    public IEnumerable<Suggestion> Open(IEnumerable<JobApplication> apps)
    {
        var known = apps.Select(a => NormalizeUrl(a.Url)).Where(u => u.Length > 0).ToHashSet();
        return Items.Where(i => !Saved.Contains(i.Id) && !Dismissed.Contains(i.Id) && !known.Contains(NormalizeUrl(i.Url)));
    }

    public static string NormalizeUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return url.Trim().ToLowerInvariant();
        var host = u.Host.ToLowerInvariant();
        if (host.StartsWith("www.")) host = host[4..];
        return host + u.AbsolutePath.TrimEnd('/');
    }
}

/// <summary>
/// Two plain-file doors for other apps on this PC, so they never have to edit Rota's own data file:
/// <list type="bullet">
/// <item><c>inbox\*.json</c>: one Suggestion per file; Rota adds each as a Saved application (works while Rota is open).</item>
/// <item><c>providers\&lt;name&gt;\provider.json</c> + <c>feed.json</c>: a list Rota shows in Discover; Rota writes the user's
/// choices to <c>decisions.json</c> in the same folder for the provider to read.</item>
/// </list>
/// Nothing here runs unless such files exist.
/// </summary>
public static class Suggestions
{
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static string InboxDir(string dataFolder) => Path.Combine(dataFolder, "inbox");
    public static string ProvidersDir(string dataFolder) => Path.Combine(dataFolder, "providers");

    /// <summary>Tells other apps this Rota reads its inbox (written at start).</summary>
    public static void Announce(string dataFolder)
    {
        Directory.CreateDirectory(InboxDir(dataFolder));
        File.WriteAllText(Path.Combine(InboxDir(dataFolder), ".supported"), "1");
    }

    /// <summary>Moves inbox files into the application list. Returns how many were added; unreadable files are set aside.</summary>
    public static int ImportInbox(string dataFolder, RotaData data, DateOnly today)
    {
        var dir = InboxDir(dataFolder);
        if (!Directory.Exists(dir)) return 0;
        var known = data.Applications.Select(a => Provider.NormalizeUrl(a.Url)).Where(u => u.Length > 0).ToHashSet();
        var added = 0;
        foreach (var file in Directory.GetFiles(dir, "*.json").Order())
        {
            Suggestion? s;
            try { s = JsonSerializer.Deserialize<Suggestion>(File.ReadAllText(file), Json); }
            catch (IOException) { continue; } // still being written: next time
            catch (JsonException) { File.Move(file, file + ".bad", overwrite: true); continue; }
            if (s is not null && (s.Role.Length > 0 || s.Company.Length > 0) && !known.Contains(Provider.NormalizeUrl(s.Url)))
            {
                var a = s.ToApplication("");
                a.Created = today;
                a.History.Add(new StageChange { On = today, Stage = Stage.Saved });
                data.Applications.Add(a);
                known.Add(Provider.NormalizeUrl(s.Url));
                added++;
            }
            File.Delete(file);
        }
        return added;
    }

    public static List<Provider> LoadProviders(string dataFolder)
    {
        var list = new List<Provider>();
        var root = ProvidersDir(dataFolder);
        if (!Directory.Exists(root)) return list;
        foreach (var dir in Directory.GetDirectories(root))
        {
            try
            {
                var manifest = Path.Combine(dir, "provider.json");
                if (!File.Exists(manifest)) continue;
                var p = JsonSerializer.Deserialize<Provider>(File.ReadAllText(manifest), Json) ?? new Provider();
                var provider = new Provider { Folder = dir, Name = p.Name.Length > 0 ? p.Name : Path.GetFileName(dir), Launch = p.Launch, ScanArgs = p.ScanArgs };
                var feed = Path.Combine(dir, "feed.json");
                if (File.Exists(feed) && JsonSerializer.Deserialize<Feed>(File.ReadAllText(feed), Json) is { } f)
                { provider.Items = f.Items; provider.Updated = f.Updated; }
                var dec = Path.Combine(dir, "decisions.json");
                if (File.Exists(dec) && JsonSerializer.Deserialize<Decisions>(File.ReadAllText(dec), Json) is { } d)
                { provider.Saved = [.. d.Saved]; provider.Dismissed = [.. d.Dismissed]; }
                list.Add(provider);
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { /* a half-written file: skip until next read */ }
        }
        return list;
    }

    public static void SaveDecisions(Provider p)
    {
        var tmp = Path.Combine(p.Folder, "decisions.json.tmp");
        File.WriteAllText(tmp, JsonSerializer.Serialize(new Decisions { Saved = [.. p.Saved], Dismissed = [.. p.Dismissed] }, Json));
        File.Move(tmp, Path.Combine(p.Folder, "decisions.json"), overwrite: true);
    }

    public sealed class Feed
    {
        public DateTime? Updated { get; set; }
        public List<Suggestion> Items { get; set; } = [];
    }

    public sealed class Decisions
    {
        public List<string> Saved { get; set; } = [];
        public List<string> Dismissed { get; set; } = [];
    }
}
