using System.Net;
using System.Text.RegularExpressions;

namespace Rota.Discover;

/// <summary>A job board: how to search it and which links on its result pages are postings.</summary>
public sealed record Board(string Name, bool NeedsBrowser, Func<string, Region, IEnumerable<string>> SearchUrls, Regex PostingLink, bool KeywordFree = false);

public static partial class Boards
{
    internal static string Slug(string kw) => Text.Fold(kw).Trim().Replace(' ', '-').Replace(".", "").Replace("#", "sharp");
    internal static string Q(string kw) => WebUtility.UrlEncode(kw);

    /// <summary>
    /// The boards to search. Empty in the public source: the site list is kept privately and compiled in from
    /// Private/*.cs when present (see .gitignore). Without it, Find jobs reads company career pages only.
    /// </summary>
    public static readonly List<Board> All = [];

    /// <summary>All 81 provinces (folded) so a card naming another city can be told apart from a nearby one.</summary>
    private static readonly string[] Provinces =
    [
        "adana", "adiyaman", "afyon", "agri", "amasya", "ankara", "antalya", "artvin", "aydin", "balikesir", "bilecik", "bingol", "bitlis", "bolu",
        "burdur", "bursa", "canakkale", "cankiri", "corum", "denizli", "diyarbakir", "edirne", "elazig", "erzincan", "erzurum", "eskisehir",
        "gaziantep", "giresun", "gumushane", "hakkari", "hatay", "isparta", "mersin", "istanbul", "izmir", "kars", "kastamonu", "kayseri",
        "kirklareli", "kirsehir", "kocaeli", "konya", "kutahya", "malatya", "manisa", "kahramanmaras", "mardin", "mugla", "mus", "nevsehir",
        "nigde", "ordu", "rize", "sakarya", "samsun", "siirt", "sinop", "sivas", "tekirdag", "tokat", "trabzon", "tunceli", "sanliurfa", "usak",
        "van", "yozgat", "zonguldak", "aksaray", "bayburt", "karaman", "kirikkale", "batman", "sirnak", "bartin", "ardahan", "igdir", "yalova",
        "karabuk", "kilis", "osmaniye", "duzce", "gebze", "avcilar", "esenyurt", "pendik", "tuzla", "kartal", "umraniye", "basaksehir",
        "beylikduzu", "kadikoy", "sisli", "besiktas", "atasehir", "maltepe", "sultanbeyli", "bagcilar", "ikitelli", "hadimkoy", "catalca",
    ];

    /// <summary>
    /// The workplace a posting states ("Lokasyon: Bursa", "Çalışma Yeri: İstanbul / Tuzla", "Location: Ankara"), or null.
    /// Only labelled places count, so an HQ address in the footer does not decide it.
    /// </summary>
    public static string? DeclaredPlace(string text)
    {
        var m = PlaceLabel().Match(text);
        if (!m.Success) return null;
        var v = Text.Squash(m.Groups[1].Value);
        return v.Length > 1 && (NamesProvince(v) || Classifier.IsRemote(v)) ? v : (Text.Fold(v) is var f && f.Length > 2 ? v : null);
    }

    public static bool NamesProvince(string text)
    {
        var f = Text.Fold(text);
        return Provinces.Any(p => f.Contains(" " + p));
    }

    private static readonly string[] NoiseStarts =
    [
        "sponsorlu", "acil", "yeni", "accessible", "tam zamanli", "yari zamanli", "is yerinde", "update", "hibrit", "uzaktan", "remote", "bugun",
        "dun", "kaydet", "basvur", "hemen basvur", "be an early", "actively hiring", "promoted", "easy apply", "kolay basvuru", "son ", "gun once",
        "saat once", "hafta once", "ay once", "dakika once", "+", "ilan", "detay", "incele", "favori", "paylas", "maas", "deneyim", "en az",
        "ozel sektor", "kamu", "engelli", "gun", "full time", "part time", "new", "cok yakinda", "sik sorulan", "goruntule",
    ];

    private static bool IsNoise(string line)
    {
        var f = Text.Fold(line).Trim();
        return f.Length < 3 || NoiseStarts.Any(n => f.StartsWith(n)) || DateLike().IsMatch(f);
    }

    /// <summary>Turns a posting link on a result page into a lead (title, company, location from the card), or null if not a near IT job.</summary>
    public static Lead? FromCard(Board b, LinkItem link, AvSettings s, out bool needsDetail)
    {
        needsDetail = false;
        var lines = link.Lines.Where(l => !IsNoise(l)).Select(CleanTitle).Where(l => l.Length > 2).ToList();
        // Result cards put the job title first and the company right after it, on every board we read.
        // Scoring only the title keeps "XYZ Yazılım Ltd." from turning a sales job into an IT job.
        var title = link.Text.Length is > 3 and < 120 && lines.Count > 0 && (lines[0].Contains(link.Text) || link.Text.Contains(lines[0])) ? lines[0]
            : link.Text.Length is > 3 and < 120 ? CleanTitle(link.Text)
            : lines.FirstOrDefault() ?? "";
        if (title.Length < 3 || Careers.IsListingName(title)) return null;
        var v = Classifier.Score(title, null, s);
        if (v.Score < 25) return null;
        var cardText = string.Join(" | ", link.Lines);
        // The company is usually the first line after the title that is neither a place nor a perk list.
        var ti = lines.FindIndex(l => l == title || l.Contains(title) || title.Contains(l));
        var company = lines.Skip(ti + 1).Concat(lines.Take(Math.Max(ti, 0)))
            .FirstOrDefault(l => !NamesProvince(l) && Classifier.NearPlace(l, s) is null && Classifier.Score(l).Score < 25 && l.Length < 90 && !l.Contains(',')) ?? "";

        if (Classifier.IsForDisabled(cardText + " " + link.Text)) return null;
        var remote = Classifier.IsRemote(cardText);
        var near = Classifier.NearPlace(cardText, s);
        if (near is null && !remote)
        {
            if (NamesProvince(cardText)) return null;   // clearly somewhere else
            needsDetail = true;                          // no place on the card: the posting page decides
        }
        if (remote && near is null && !s.ShowRemote) return null;

        var now = DateTime.Now;
        return new Lead
        {
            Id = Text.Hash(Text.NormalizeUrl(link.Url)),
            Title = Text.Cut(title, 140),
            Company = Text.Cut(company, 90),
            Url = link.Url,
            Source = b.Name,
            Location = near ?? (remote ? "Uzaktan" : ""),
            Remote = remote,
            LocationUnclear = needsDetail,
            FirstSeen = now,
            LastSeen = now,
            Score = v.Score,
            Reasons = v.Reasons,
        };
    }

    /// <summary>Fills a card lead from its posting page (schema.org data or page text). False when it turns out not to be near.</summary>
    public static bool Complete(Lead lead, Page page, AvSettings s)
    {
        if (!page.Ok) return !lead.LocationUnclear; // could not check: keep only leads whose place was known
        var doc = Html.Parse(page.Html);
        var posting = Html.JobPostings(doc, page.Url).FirstOrDefault();
        var body = posting?.Description is { Length: > 0 } d ? d : Text.Cut(Html.VisibleText(doc, 12000), 6000);
        var where = posting?.Location ?? "";
        if (posting is not null)
        {
            if (posting.Company.Length > 0) lead.Company = posting.Company;
            lead.Posted ??= posting.Posted;
            lead.Remote |= posting.Remote;
            if (posting.Logo.Length > 0) lead.Logo = posting.Logo;
        }
        // Boards show the company's logo as an image named after it; only a real web image is kept.
        if (lead.Logo.Length == 0 && lead.Company.Length > 2)
        {
            var name = Text.Fold(lead.Company).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            var img = doc.QuerySelectorAll("img[src]").FirstOrDefault(i =>
                name.Length > 2 && Text.Fold((i.GetAttribute("alt") ?? "") + " " + (i.GetAttribute("title") ?? "")).Contains(name));
            if (img is not null && Uri.TryCreate(new Uri(page.Url), img.GetAttribute("src"), out var u) && u.Scheme == "https" && !u.AbsolutePath.EndsWith(".svg"))
                lead.Logo = u.ToString();
        }
        if (Classifier.IsForDisabled(lead.Title + " " + lead.Company + " " + (posting?.Company ?? "") + " " + Text.Cut(body, 3000))) return false;
        var v = Classifier.Score(lead.Title, body, s);
        lead.Score = Math.Max(lead.Score, v.Score);
        foreach (var r in v.Reasons) if (!lead.Reasons.Contains(r)) lead.Reasons.Add(r);
        // Only a posting's own description is shown; a page's full text starts with its menus.
        lead.Snippet = posting?.Description is { Length: > 0 } own ? Text.Cut(own, 700) : "";

        if (lead.LocationUnclear)
        {
            var near = Classifier.NearPlace(where.Length > 0 ? where : body, s);
            if (near is not null) { lead.Location = near; lead.LocationUnclear = false; }
            else if (lead.Remote || Classifier.IsRemote(where + " " + Text.Cut(body, 1500))) { lead.Remote = true; lead.Location = "Uzaktan"; lead.LocationUnclear = false; if (!s.ShowRemote) return false; }
            else if (where.Length > 0) return false; // the posting names another place
        }
        return true;
    }

    private static string CleanTitle(string t)
    {
        foreach (var noise in new[] { "Sponsorlu İlan", "accessible", "Acil" }) t = t.Replace(noise, "", StringComparison.OrdinalIgnoreCase);
        return Text.Squash(t);
    }

    [GeneratedRegex(@"^\d{1,2}[ ./]")] private static partial Regex DateLike();
    [GeneratedRegex(@"(?:Lokasyon|Çalışma Yeri|Çalışma Lokasyonu|İş Yeri|Görev Yeri|Konum|Şehir|İl|Location|Work Location)\s*[:：]\s*([^\n|]{2,60})", RegexOptions.IgnoreCase)] private static partial Regex PlaceLabel();
}
