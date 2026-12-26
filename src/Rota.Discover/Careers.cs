using AngleSharp.Dom;

namespace Rota.Discover;

public sealed record CareerResult(List<Lead> Leads, List<string> CareerUrls, bool OpenApplication, string HrEmail, string Error);

/// <summary>
/// Walks a company website: home page → career / HR pages (found by link words or common paths) → posting pages.
/// Postings come from schema.org data, from links and headings that read like IT job titles, and (optionally)
/// from Claude reading the career page.
/// </summary>
public static class Careers
{
    // Folded words that mark a link to the career / HR area.
    private static readonly (string Word, int Weight)[] LinkWords =
    [
        (" kariyer", 10), (" career", 10), (" insan kaynak", 10), (" acik pozisyon", 10), (" is ilan", 9), (" is basvuru", 9),
        (" basvuru formu", 7), (" jobs ", 8), (" job ", 6), (" vacanc", 8), (" join us", 7), (" bize katil", 8), (" ekibimize katil", 8),
        (" calisma hayati", 6), (" human resources", 9), (" ik ", 7), (" hr ", 6), (" is firsat", 8), (" pozisyon", 6), (" ilanlar", 6),
        (" istihdam", 5), (" personel alim", 8), (" eleman alim", 8), (" staj", 5), (" ise alim", 8), (" ozgecmis", 6), (" cv ", 5),
    ];

    private static readonly string[] CommonPaths =
        ["/kariyer", "/tr/kariyer", "/insan-kaynaklari", "/tr/insan-kaynaklari", "/ik", "/careers", "/career", "/en/careers", "/is-basvurusu", "/kariyer.html", "/insan-kaynaklari.html"];

    /// <summary>Job boards and hiring systems a company page may link to for its openings.</summary>
    private static readonly string[] AtsHosts =
    [
        "kariyer.net", "linkedin.com", "secretcv.com", "eleman.net", "isbul.net", "yenibiris.com", "peoplise", "hrpeak", "workable.com",
        "lever.co", "greenhouse.io", "smartrecruiters.com", "personio", "bamboohr.com", "teamtailor", "recruitee.com", "successfactors",
        "myworkdayjobs.com", "ashbyhq.com", "taleo.net", "inoportal.com", "kariyerkapisi", "hrweb", "isealim", "peoplebox", "jobvite", "icims.com", "breezy.hr",
    ];

    // Job boards are searched on their own; a company page that links to them would only bring their whole listing.
    private static readonly string[] BoardHosts = ["kariyer.net", "linkedin.com", "secretcv.com", "eleman.net", "isbul.net", "yenibiris.com", "indeed.com", "glassdoor"];

    public static int LinkScore(LinkItem l)
    {
        var f = Text.Fold(l.Text + " " + Uri.UnescapeDataString(l.Url).Replace('/', ' ').Replace('-', ' ').Replace('_', ' ').Replace('.', ' '));
        return LinkWords.Where(w => f.Contains(w.Word)).Sum(w => w.Weight);
    }

    /// <summary>A hiring system (not a job board) where companies keep their own openings.</summary>
    private static readonly string[] Social = ["facebook.", "instagram.", "twitter.", "x.com", "youtube.", "tiktok.", "wa.me", "whatsapp.", "google.", "apple.com", "play.google"];

    public static bool IsBoardOrSocial(string url) =>
        BoardHosts.Any(h => Text.Host(url).Contains(h)) || Social.Any(h => Text.Host(url).Contains(h)) || SiteFinder.LooksLikeDirectory(url);

    public static bool IsAts(string url) => AtsHosts.Any(h => Text.Host(url).Contains(h)) && !BoardHosts.Any(h => Text.Host(url).Contains(h));

    /// <summary>"Yazılım Uzmanı iş ilanları", "… 20.744 açık iş ilanı": a listing page's name, not a job.</summary>
    public static bool IsListingName(string t)
    {
        var f = Text.Fold(t);
        return f.EndsWith(" ilanlari ") || f.Contains(" is ilanlari") || f.Contains(" acik is ilani") || f.Contains(" ilani bulundu");
    }

    /// <summary>Pages whose guessed titles the user hid twice as "not for me": only clear postings are taken from them now.</summary>
    public static HashSet<string> QuietPages { get; set; } = [];

    private static readonly string[] PostingMarks =
    [
        " basvur", " nitelik", " is tanimi", " aranan", " son basvuru", " ozgecmis", " cv ", " ise alim", " tam zamanli", " yari zamanli",
        " requirements", " qualifications", " responsibilities", " apply", " full time", " part time", " gorev tanimi", " is ilani", " acik pozisyon",
    ];

    /// <summary>A career-area page, or a page that reads like a posting (two or more posting words): its titles are real openings.</summary>
    public static bool PostingEvidence(string pageUrl, string pageText)
    {
        var u = Text.Fold(Uri.UnescapeDataString(pageUrl).Replace('/', ' ').Replace('-', ' ').Replace('_', ' ')) + " ";
        if (u.Contains(" kariyer") || u.Contains(" career") || u.Contains(" insan kaynak") || u.Contains(" ik ") || u.Contains(" jobs ") || u.Contains(" ilan")
            || u.Contains(" pozisyon") || u.Contains(" is basvuru") || u.Contains(" vacanc")) return true;
        var f = Text.Fold(pageText) + " ";
        return PostingMarks.Count(f.Contains) >= 2;
    }

    public static bool SameSite(string a, string b) => Text.Domain(a) == Text.Domain(b);

    public static async Task<CareerResult> ScanAsync(Employer emp, IFetcher fetcher, AvSettings s, CancellationToken ct, IJudge? judge = null)
    {
        var errors = "";
        // A job board stored as the career page (a LinkedIn company page) lists other firms' jobs too: never read it as the company's own.
        emp.CareerUrls.RemoveAll(IsBoardOrSocial);
        var careerUrls = new List<string>(emp.CareerUrls);

        // 1) Career pages: reuse what we found before (refreshed every 30 days), otherwise look from the home page.
        if (careerUrls.Count == 0 || emp.CareersFound is null || DateTime.Now - emp.CareersFound > TimeSpan.FromDays(30))
        {
            var home = await fetcher.GetAsync(emp.Website, ct);
            if (!home.Ok) return new CareerResult([], careerUrls, false, "", home.Error.Length > 0 ? home.Error : $"HTTP {home.Status}");
            var doc = Html.Parse(home.Html);
            var links = Html.Links(doc, home.Url);
            // Pages drawn by JavaScript show almost no links to plain HTTP: open them in the real browser.
            if (links.Count < 6 && fetcher is SmartFetcher { HasBrowser: true } sf)
            {
                var rendered = await sf.BrowserAsync(home.Url, ct);
                if (rendered.Ok) { home = rendered; doc = Html.Parse(home.Html); links = Html.Links(doc, home.Url); }
            }
            careerUrls = links
                .Where(l => (SameSite(l.Url, home.Url) || IsAts(l.Url)) && !IsBoardOrSocial(l.Url))
                .Select(l => (l.Url, Score: LinkScore(l)))
                .Where(x => x.Score >= 6)
                .GroupBy(x => Text.NormalizeUrl(x.Url)).Select(g => g.OrderByDescending(x => x.Score).First())
                .OrderByDescending(x => x.Score).Take(3).Select(x => x.Url).ToList();

            if (careerUrls.Count == 0)
            {
                // No visible link: try the usual addresses.
                var root = new Uri(home.Url).GetLeftPart(UriPartial.Authority);
                foreach (var p in CommonPaths)
                {
                    var tryPage = await fetcher.GetAsync(root + p, ct);
                    if (tryPage.Ok && Text.Fold(Html.VisibleText(Html.Parse(tryPage.Html), 6000)) is var f
                        && (f.Contains(" kariyer") || f.Contains(" insan kaynak") || f.Contains(" career") || f.Contains(" basvuru")))
                    { careerUrls.Add(tryPage.Url); break; }
                }
            }
            emp.CareersFound = DateTime.Now;
            // The home page itself sometimes lists openings ("Personel alımı: Bilgi İşlem Sorumlusu").
            if (careerUrls.Count == 0) careerUrls.Add(home.Url);
        }

        // 2) Read the career pages and one level of posting links under them.
        var leads = new Dictionary<string, Lead>();
        var open = false;
        var email = "";
        var visited = new HashSet<string>();
        // Career pages to read; grows when a career page points to an outside hiring site (e.g. cv.inoportal.com/firma/ilanlar).
        var queue = careerUrls.Take(3).ToList();
        for (var qi = 0; qi < queue.Count && qi < 6; qi++)
        {
            var cu = queue[qi];
            if (!visited.Add(Text.NormalizeUrl(cu))) continue;
            // A known hiring system with a public feed: read the feed, not its script-drawn page.
            if (AtsApi.FeedFor(cu) is { } feed)
            {
                var fp = await fetcher.GetAsync(feed, ct);
                if (fp.Ok)
                {
                    var now = DateTime.Now;
                    foreach (var j in AtsApi.Parse(feed, fp.Html))
                    {
                        var v = Classifier.Score(j.Title, j.Description, s);
                        if (v.Score < 25 || Classifier.IsForDisabled(j.Title + " " + j.Description)) continue;
                        var remote = Classifier.IsRemote(j.Location);
                        if (j.Location.Length > 0 && Classifier.NearPlace(j.Location, s) is null && !remote) continue;
                        var lead = Make(j.Title, j.Url, emp, j.Location, j.Description, null, v, now, remote);
                        leads.TryAdd(lead.Id, lead);
                    }
                    continue;
                }
            }
            var page = await fetcher.GetAsync(cu, ct);
            if (!page.Ok) { errors = page.Error.Length > 0 ? page.Error : $"HTTP {page.Status}"; continue; }
            var doc = Html.Parse(page.Html);
            // A career page drawn by JavaScript (almost no text or links over plain HTTP): read it in the real browser.
            if (fetcher is SmartFetcher { HasBrowser: true } sf2 && (Html.Links(doc, page.Url).Count < 8 || Html.VisibleText(Html.Parse(page.Html), 2000).Length < 400))
            {
                var rendered = await sf2.BrowserAsync(page.Url, ct);
                if (rendered.Ok && rendered.Html.Length > page.Html.Length / 2) { page = rendered; doc = Html.Parse(page.Html); }
            }
            var text = Html.VisibleText(Html.Parse(page.Html), 30000);
            var ftext = Text.Fold(text);
            open |= ftext.Contains(" genel basvuru") || ftext.Contains(" acik basvuru") || ftext.Contains(" cv gonder") || ftext.Contains(" ozgecmis")
                    || ftext.Contains(" basvuru formu") || ftext.Contains(" is basvuru");
            if (email.Length == 0) email = PickHrEmail(text, page.Html) ?? "";

            foreach (var l in Extract(doc, page.Url, emp, s)) leads.TryAdd(l.Id, l);

            // Outside hiring systems we do not know by name: follow links that read like "İlanlar", "Açık pozisyonlar", "Başvur".
            foreach (var ext in Html.Links(doc, page.Url)
                         .Where(l => !SameSite(l.Url, page.Url) && !IsBoardOrSocial(l.Url) && LinkScore(l) >= 6)
                         .Select(l => l.Url).Distinct().Take(2))
            {
                if (queue.Any(q => Text.NormalizeUrl(q) == Text.NormalizeUrl(ext))) continue;
                queue.Add(ext);
                if (!careerUrls.Contains(ext)) careerUrls.Add(ext);
            }

            // Posting links: anything under the career area that reads like a job or like an IT title.
            var postLinks = Html.Links(doc, page.Url)
                .Where(l => (SameSite(l.Url, page.Url) || IsAts(l.Url)) && !visited.Contains(Text.NormalizeUrl(l.Url)) && !queue.Contains(l.Url))
                .Where(l => Classifier.Score(l.Text, null, s).Score >= 25 || LooksLikePostingUrl(l.Url))
                .Take(15).ToList();
            foreach (var pl in postLinks)
            {
                if (!visited.Add(Text.NormalizeUrl(pl.Url))) continue;
                if (IsAts(pl.Url) && !SameSite(pl.Url, page.Url) && Classifier.Score(pl.Text, null, s).Score < s.MinScore) continue;
                var sub = await fetcher.GetAsync(pl.Url, ct);
                if (!sub.Ok) continue;
                var sdoc = Html.Parse(sub.Html);
                foreach (var l in Extract(sdoc, sub.Url, emp, s, pl.Text)) leads.TryAdd(l.Id, l);
            }

            // 3) Claude reads a career page whose openings the rules could not make out (images, odd markup).
            if (judge is not null && leads.Count == 0 && JobsLikely(ftext))
                foreach (var l in await judge.ReadCareerPageAsync(emp.Name, page.Url, text, ct))
                {
                    l.EmployerId = emp.Id;
                    leads.TryAdd(l.Id, l);
                }
        }

        return new CareerResult(Dedupe(leads.Values), careerUrls, open, email, leads.Count == 0 ? errors : "");
    }

    /// <summary>
    /// One lead per job: a list item, its detail page and the English copy all say "Bilgi İşlem Uzmanı".
    /// Titles whose IT part is the same collapse into the shortest one, preferring a detail-page link.
    /// </summary>
    public static List<Lead> Dedupe(IEnumerable<Lead> leads)
    {
        var kept = new List<Lead>();
        foreach (var l in leads.OrderBy(l => l.Title.Length).ThenByDescending(l => l.Snippet.Length))
        {
            var f = Text.Fold(l.Title);
            var twin = kept.FirstOrDefault(k => f.Contains(Text.Fold(k.Title).Trim()) || Text.Fold(k.Title).Contains(f.Trim()));
            if (twin is null) { kept.Add(l); continue; }
            if (twin.Snippet.Length == 0 && l.Snippet.Length > 0) twin.Snippet = l.Snippet;
            if (LooksLikePostingUrl(l.Url) && !LooksLikePostingUrl(twin.Url)) { twin.Url = l.Url; twin.Id = l.Id; }
            twin.Score = Math.Max(twin.Score, l.Score);
            twin.Unsure &= l.Unsure; // one clear copy (a detail page) vouches for the job
        }
        return kept;
    }

    /// <summary>A page about what the firm sells ("/hizmetlerimiz/…", "/cozumlerimiz/…"): its headings are services, not jobs.</summary>
    public static bool IsServicePage(string url)
    {
        var p = Text.Fold(Uri.UnescapeDataString(url).Replace('/', ' ').Replace('-', ' '));
        return p.Contains(" hizmetlerimiz") || p.Contains(" cozumlerimiz") || p.Contains(" urunlerimiz") || p.Contains(" urunler ") || p.Contains(" products ")
               || p.Contains(" services ") || p.Contains(" solutions ") || p.Contains(" politikalar");
    }

    private static readonly string[] Abroad =
    [
        " uk ", " ireland", " india", " bengaluru", " bangalore", " mumbai", " hyderabad", " pune", " london", " usa ", " united states",
        " germany", " poland", " netherlands", " singapore", " dubai", " mexico", " brazil", " china", " philippines", " indonesia",
        " vietnam", " thailand", " nigeria", " kenya", " egypt", " pakistan", " bangladesh", " argentina", " colombia", " canada", " australia",
    ];

    /// <summary>A job a global group posts for another country ("…/en/job/bengaluru/…", "Data Analyst – UK and Ireland").</summary>
    public static bool NamesAbroad(string titleAndUrl)
    {
        var f = Text.Fold(Uri.UnescapeDataString(titleAndUrl).Replace('/', ' ').Replace('-', ' ').Replace('_', ' ')) + " ";
        return Abroad.Any(f.Contains);
    }

    private static bool LooksLikePostingUrl(string url)
    {
        var f = Text.Fold(Uri.UnescapeDataString(url).Replace('/', ' ').Replace('-', ' '));
        return f.Contains(" ilan") || f.Contains(" detay") || f.Contains(" pozisyon") || f.Contains(" position") || f.Contains(" job") || f.Contains(" vacanc") || f.Contains(" opening");
    }

    private static bool JobsLikely(string ftext) =>
        ftext.Contains(" acik pozisyon") || ftext.Contains(" is ilan") || ftext.Contains(" aranan nitelik") || ftext.Contains(" aday")
        || ftext.Contains(" alim yapilacak") || ftext.Contains(" personel alim") || ftext.Contains(" open position");

    private static string? PickHrEmail(string text, string html)
    {
        var all = Text.Emails(text + " " + html).Where(e => !e.EndsWith(".png") && !e.EndsWith(".jpg") && !e.Contains("sentry") && !e.Contains("example")).ToList();
        return all.FirstOrDefault(e => e.StartsWith("ik@") || e.StartsWith("hr@") || e.Contains("insankaynak") || e.Contains("kariyer") || e.Contains("career") || e.StartsWith("cv@") || e.Contains("basvuru"))
               ?? null;
    }

    /// <summary>Leads in one page: schema.org postings first, else title-like texts that score as IT.</summary>
    public static List<Lead> Extract(IDocument doc, string pageUrl, Employer emp, AvSettings s, string? linkText = null)
    {
        var now = DateTime.Now;
        var list = new List<Lead>();
        foreach (var p in Html.JobPostings(doc, pageUrl))
        {
            var v = Classifier.Score(p.Title, p.Description, s);
            if (v.Score < 25 || Classifier.IsForDisabled(p.Title + " " + p.Description)) continue;
            // A posting with a place far away (an ATS of a global group) is not for us.
            if (p.Location.Length > 0 && Classifier.NearPlace(p.Location, s) is null && !p.Remote && !Classifier.IsRemote(p.Location)) continue;
            if (p.Location.Length == 0 && NamesAbroad(p.Title + " " + p.Url)) continue;
            var lead = Make(p.Title, p.Url, emp, p.Location, p.Description, p.Posted, v, now, p.Remote);
            lead.Logo = p.Logo;
            list.Add(lead);
        }
        if (list.Count > 0) return list;

        var seen = new HashSet<string>();
        // A page that states its workplace ("Lokasyon: Ankara") speaks for every title on it that names no place itself.
        var pagePlace = Boards.DeclaredPlace(Html.VisibleText(Html.Parse(doc.DocumentElement.OuterHtml), 12000));
        var pageFar = pagePlace is not null && Classifier.NearPlace(pagePlace, s) is null && !Classifier.IsRemote(pagePlace);
        var sure = PostingEvidence(pageUrl, Html.VisibleText(doc, 12000));
        // The user hid this page's guesses before: take only what reads as a posting.
        if (!sure && QuietPages.Contains(Text.NormalizeUrl(pageUrl))) return list;
        foreach (var (t, url, context) in Html.TitleCandidates(doc, pageUrl))
        {
            var v = Classifier.Score(t, null, s);
            if (v.Score < 40 || Classifier.IsForDisabled(t) || !seen.Add(Text.Fold(t))) continue;
            // Menu items like "Yazılım Çözümlerimiz" are not jobs: on a non-career page require a job word too.
            if (!LooksLikeJobTitle(t)) continue;
            // Chains list every branch's openings on one page: keep the ones for a nearby branch, drop other cities.
            var card = string.Join(" | ", context.Append(t));
            var place = Classifier.NearPlace(card, s);
            var remote = Classifier.IsRemote(card);
            if (place is null && !remote && (Boards.NamesProvince(card) || pageFar)) continue;
            place ??= pagePlace is not null ? Classifier.NearPlace(pagePlace, s) : null;
            var target = url is not null && (SameSite(url, pageUrl) || IsAts(url)) ? url : pageUrl;
            if (IsServicePage(target) || (place is null && NamesAbroad(t + " " + target))) continue;
            // A group's worldwide career site (careers.unilever.com) lists every country: keep only a title that names a nearby place.
            if (place is null && !remote && emp.Website.Length > 0 && !SameSite(target, emp.Website) && !IsAts(target)) continue;
            var guess = Make(t, target, emp, place ?? (remote ? "Uzaktan" : ""), "", null, v, now, remote);
            guess.Unsure = !sure; guess.Page = pageUrl;
            list.Add(guess);
            if (list.Count >= 12) break;
        }
        // A long list where no title names a nearby place is a global group's job board (all countries): keep none of it
        // unless a title states a nearby place. Local firms list a handful of jobs, not dozens.
        var placed = list.Count(l => Classifier.NearPlace(l.Location, s) is not null);
        if (list.Count >= 5 && placed == 0) list.Clear();
        else if (list.Count >= 5) list.RemoveAll(l => Classifier.NearPlace(l.Location, s) is null && !l.Remote);

        // A posting page reached from a link whose text named the job: use that as the title.
        if (list.Count == 0 && linkText is { Length: > 3 } && LooksLikeJobTitle(linkText) && Classifier.Score(linkText, Html.VisibleText(doc, 8000), s) is { Score: >= 40 } lv)
        {
            var body = Html.VisibleText(doc, 12000);
            // A posting page that names its workplace ("Lokasyon: Ankara") elsewhere is another branch's job.
            if (Boards.DeclaredPlace(body) is { } declared && Classifier.NearPlace(declared, s) is null && !Classifier.IsRemote(declared)) return list;
            var place = Boards.DeclaredPlace(body) is { } d2 ? Classifier.NearPlace(d2, s) : null;
            var fromLink = Make(linkText, pageUrl, emp, place ?? "", Text.Cut(body, 600), null, lv, now, false);
            fromLink.Unsure = !sure; fromLink.Page = pageUrl;
            list.Add(fromLink);
        }
        return Dedupe(list);
    }

    private static readonly string[] JobWords =
    [
        " uzman", " sorumlu", " muhendis", " gelistirici", " developer", " engineer", " specialist", " stajyer", " intern ", " sef",
        " yonetici", " mudur", " manager", " teknisyen", " programci", " analist", " analyst", " admin ", " destek ", " support ",
        " yetkili", " eleman", " personel", " asistan", " assistant", " lead ", " lider", " danisman", " consultant", " architect",
        " mimar", " operator", " memur", " tekniker", " yazilimci", " ilan", " aranıyor", " araniyor", " alinacak",
        " ogretmen", " egitmen", " rehber", " editor", " redaktor", " yazar", " gorevli", " koordinator", " kutuphane", " arsiv",
        " sekreter", " temsilci", " calisan", " ozel ders", " arastirmaci", " dokumantasyon", " buro", " ofis personel",
    ];

    private static readonly string[] NotJobs =
    [
        " cozum", " hizmet", " urun", " solution", " service", " product", " hakkimizda", " haber", " blog", " projeler", " referans",
        " politika", " beyan", " taahhut", " taahhud", " duyuru", " kvkk", " gizlilik", " cerez", " olay", " toplanti", " birimi ",
        " mudurlugu ", " icin ", " for developers", " teklif al", " iletisim", " sourcing", " network:", " offers", " opportunit", " kurul", " yonetmelik", " mevzuat",
    ];

    /// <summary>Short, title-like text with a job word, not a menu item, policy or sentence.</summary>
    public static bool LooksLikeJobTitle(string t)
    {
        var f = Text.Fold(t);
        var words = f.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        var trimmed = t.Trim();
        // Bullet points and sentences from a posting's body are not titles.
        if (trimmed.Length == 0 || !char.IsLetterOrDigit(trimmed[0]) || trimmed[^1] is ',' or ';' or ':'
            || f.Contains("bilecek") || f.Contains(" sahip ") || f.Contains(" olan ") || f.Contains(" konularinda ")) return false;
        // Sentences that speak to the reader ("Bankamızın ilanlarını inceleyin") are page text, not a job title.
        if (f.Split(' ', StringSplitOptions.RemoveEmptyEntries) is var ws && ws.Any(w => w.EndsWith("iniz") || w.EndsWith("imiz") || w.Contains("imizin") || w.Contains("imizde")
            || w.Contains("imizdeki") || w is "inceleyin" or "tiklayin" or "basvurun" or "edin" or "olun" or "bakin" or "katilin" or "gonderin" or "ulasin")) return false;
        // A sentence ("… ilkelere uygunluğu esas alırız.") or a product list ("Ekmek miksleri, ekşi hamurlar, …") is not a title.
        if ((trimmed[^1] == '.' && words >= 5) || trimmed.Count(ch => ch == ',') >= 2) return false;
        // A service the firm sells ("Bilgi İşlem Danışmanlık", "BT Güvenliği Danışmanlığı") is not a job.
        if (f.TrimEnd().EndsWith("danismanlik") || f.TrimEnd().EndsWith("danismanligi") || f.TrimEnd().EndsWith("hizmetleri") || f.TrimEnd().EndsWith("cozumleri")) return false;
        return t.Length <= 90 && words <= 11 && JobWords.Any(f.Contains) && !NotJobs.Any(f.Contains) && !IsListingName(t);
    }

    private static Lead Make(string title, string url, Employer emp, string loc, string desc, DateOnly? posted, Verdict v, DateTime now, bool remote) => new()
    {
        Id = Text.Hash(Text.NormalizeUrl(url) + "|" + Text.Fold(title)),
        Title = Text.Cut(Text.Squash(title), 140),
        Company = emp.Name,
        Url = url,
        Source = "Şirket sitesi",
        Location = loc.Length > 0 ? loc : (emp.DistanceKm > 0 ? $"{emp.DistanceKm:0} km" : ""),
        Remote = remote,
        Snippet = Text.Cut(desc, 700),
        Posted = posted,
        FirstSeen = now,
        LastSeen = now,
        Score = v.Score,
        Reasons = v.Reasons,
        EmployerId = emp.Id,
    };
}
