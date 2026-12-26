namespace Rota.Discover;

public sealed record ScanProgress(string Step, int Done, int Total, string Detail);

public sealed class ScanReport
{
    public List<Lead> NewLeads { get; } = [];
    public int SitesScanned { get; set; }
    public int SitesFailed { get; set; }
    public int NewEmployers { get; set; }
    public int WebsitesFound { get; set; }
    public List<string> Problems { get; } = [];
    public bool Cancelled { get; set; }
}

public sealed class ScanOptions
{
    public bool Companies { get; init; } = true;
    public bool Boards { get; init; } = true;
    public bool ForceAll { get; init; }
    public int MaxWebsiteSearches { get; init; } = 200;
    public int Parallel { get; init; } = 6;
    public int DirectoryBackfill { get; init; } = 500;
}

/// <summary>
/// One full sweep: refresh the map list (weekly), find missing websites, read company career pages, search the
/// job boards, let Claude settle unclear ones, then merge into the saved data without losing what the user marked.
/// </summary>
public sealed class Scanner(AvData data, SmartFetcher fetcher, IJudge? judge, Action<ScanProgress> progress, Action? checkpoint = null)
{
    private readonly object _lock = new();
    private AvSettings S => data.Settings;
    private string DirName => S.DirectoryName.Length > 0 ? S.DirectoryName : "Firma rehberi";

    public async Task<ScanReport> RunAsync(ScanOptions opt, CancellationToken ct)
    {
        var report = new ScanReport();
        var found = new List<Lead>();
        SiteFinder.PlaceWords = [.. S.Places.Append(S.Province).Append(S.HomeName).SelectMany(p => Text.Fold(p).Split(' ', StringSplitOptions.RemoveEmptyEntries))];
        Revalidate(data);
        try
        {
            // Learnt from the user: a page whose guessed titles were hidden twice gives only clear postings from now on.
            Careers.QuietPages = data.Leads.Where(l => l.Unsure && l.State == LeadState.Dismissed && l.Page.Length > 0)
                .GroupBy(l => Text.NormalizeUrl(l.Page)).Where(g => g.Count() >= 2).Select(g => g.Key).ToHashSet();
            if (opt.Companies)
            {
                await RefreshMapAsync(report, opt.ForceAll, ct);
                await DiscoverAsync(report, opt, ct);
                checkpoint?.Invoke(); // a sweep cut short keeps what each finished step found
                await FindWebsitesAsync(report, opt, ct);
                checkpoint?.Invoke();
                found.AddRange(await ScanCompaniesAsync(report, opt, ct));
                if (judge is not null) await ReviewAsync(found, ct);
                Merge(found, report); found.Clear();
                checkpoint?.Invoke();
            }
            if (opt.Boards) found.AddRange(await ScanBoardsAsync(report, ct));
            if (judge is not null) await ReviewAsync(found, ct);
        }
        catch (OperationCanceledException) { report.Cancelled = true; }

        Merge(found, report);
        data.LastScan = DateTime.Now;
        progress(new ScanProgress("Bitti", 1, 1, report.Cancelled ? "Durduruldu; o ana kadar bulunanlar kaydedildi." : ""));
        return report;
    }

    // ---------- 1. Map ----------

    private async Task RefreshMapAsync(ScanReport report, bool force, CancellationToken ct)
    {
        if (!force && data.LastOsm is { } last && DateTime.Now - last < TimeSpan.FromDays(7) && data.Employers.Count > 0) return;
        progress(new ScanProgress("Harita", 0, 1, "Çevredeki fabrika, hastane ve şirketler aranıyor…"));
        try
        {
            var list = await Osm.FetchAsync(S, d => progress(new ScanProgress("Harita", 0, 1, d)), ct);
            var byId = data.Employers.GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First());
            var byName = data.Employers.GroupBy(e => Text.Fold(e.Name).Trim()).ToDictionary(g => g.Key, g => g.First());
            foreach (var e in list)
            {
                if (byId.TryGetValue(e.Id, out var old) || byName.TryGetValue(Text.Fold(e.Name).Trim(), out old))
                {
                    old.Lat = e.Lat; old.Lon = e.Lon; old.DistanceKm = e.DistanceKm; old.Kind = e.Kind == EmployerKind.Other ? old.Kind : e.Kind;
                    if (old.Website.Length == 0 && e.Website.Length > 0) { old.Website = e.Website; old.WebsiteFrom = "Harita"; }
                    continue;
                }
                e.Added = DateTime.Now;
                data.Employers.Add(e);
                report.NewEmployers++;
            }
            data.LastOsm = DateTime.Now;
            SetSource("Harita (OpenStreetMap)", true, list.Count, $"{list.Count} kurum");
        }
        catch (InvalidOperationException ex)
        {
            report.Problems.Add(ex.Message);
            SetSource("Harita (OpenStreetMap)", false, 0, ex.Message);
        }
    }

    // ---------- 1b. New workplaces from directories ----------

    private async Task DiscoverAsync(ScanReport report, ScanOptions opt, CancellationToken ct)
    {
        var found = new List<(Found F, string Id)>();
        try
        {
            // Zone member lists change slowly: weekly.
            if (S.ZoneLists.Count > 0 && (opt.ForceAll || data.LastZoneLists is null || DateTime.Now - data.LastZoneLists > TimeSpan.FromDays(7)))
            {
                var n = 0;
                foreach (var url in S.ZoneLists)
                {
                    progress(new ScanProgress("Yeni kurumlar", n++, S.ZoneLists.Count, Text.Host(url)));
                    var p = await fetcher.GetAsync(url, ct);
                    if (p.Ok) found.AddRange(Directories.ParseZoneList(p.Html, p.Url).Select(f => (f, "osb:" + Text.Hash(Text.Fold(f.Name) + f.Website))));
                }
                data.LastZoneLists = DateTime.Now;
            }

            // Numbered directory: newest numbers every sweep, plus a slice of the older ones until all are read once.
            var misses = 0; var checkedDir = 0;
            async Task<bool> Probe(int id)
            {
                var p = await fetcher.GetAsync(S.DirectoryUrl.Replace("{id}", id.ToString()), ct);
                checkedDir++;
                if (checkedDir % 25 == 0) progress(new ScanProgress("Yeni kurumlar", checkedDir, opt.DirectoryBackfill + 40, $"{DirName} #{id}"));
                if (!p.Ok || Directories.ParseMember(p.Html, DirName) is not { } f) return false;
                found.Add((f, "dir:" + id));
                if (id > data.DirectoryMaxId) data.DirectoryMaxId = id;
                return true;
            }
            if (!S.DirectoryUrl.Contains("{id}")) return;
            var next = Math.Max(data.DirectoryMaxId, data.DirectoryNextId) + 1;
            for (var id = next; misses < 15 && id < next + 60; id++) misses = await Probe(id) ? 0 : misses + 1;
            if (data.DirectoryMaxId == 0 || data.DirectoryNextId <= data.DirectoryMaxId)
            {
                var stop = data.DirectoryNextId + opt.DirectoryBackfill; // fixed before the loop: DirectoryNextId moves inside it
                for (var id = data.DirectoryNextId; id < stop; id++) { await Probe(id); data.DirectoryNextId = id + 1; }
            }
            SetSource(DirName, true, 0, $"{data.DirectoryNextId - 1}/{data.DirectoryMaxId} kayıt okundu");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { report.Problems.Add("Rehber: " + ex.Message); SetSource(DirName, false, 0, Text.Cut(ex.Message, 100)); }
        finally { foreach (var (f, id) in found) AddEmployer(f, id, report); }
    }

    private static EmployerKind KindOf(string name)
    {
        var f = Text.Fold(name);
        return f.Contains(" hastane") || f.Contains(" tip merkez") || f.Contains(" saglik") || f.Contains(" poliklinik") ? EmployerKind.Hospital
            : f.Contains(" universite") ? EmployerKind.University
            : f.Contains(" sanayi") || f.Contains(" san ") || f.Contains(" fabrika") || f.Contains(" uretim") ? EmployerKind.Factory
            : EmployerKind.Office;
    }

    /// <summary>Adds a workplace unless it is already known by name or website.</summary>
    private void AddEmployer(Found f, string id, ScanReport report)
    {
        var key = Text.Fold(f.Name).Trim();
        var domain = f.Website.Length > 0 ? Text.Domain(f.Website) : "";
        var old = data.Employers.FirstOrDefault(e => e.Id == id || Text.Fold(e.Name).Trim() == key || (domain.Length > 0 && e.Website.Length > 0 && Text.Domain(e.Website) == domain));
        if (old is not null)
        {
            if (old.Website.Length == 0 && f.Website.Length > 0) { old.Website = f.Website; old.WebsiteFrom = f.From; }
            return;
        }
        data.Employers.Add(new Employer
        {
            Id = id, Name = Text.Cut(f.Name, 120), Kind = KindOf(f.Name), Website = f.Website, WebsiteFrom = f.Website.Length > 0 ? f.From : "",
            Added = DateTime.Now, LastError = f.Where.Length > 0 ? "" : "",
        });
        report.NewEmployers++;
    }

    // ---------- 2. Websites ----------

    private async Task FindWebsitesAsync(ScanReport report, ScanOptions opt, CancellationToken ct)
    {
        var todo = data.Employers
            .Where(e => !e.Ignored && e.Website.Length == 0 && (e.Kind != EmployerKind.Other || e.Id.StartsWith("web:")) && SiteFinder.NameTokens(e.Name).Count > 0)
            .Where(e => e.WebsiteSearched is null || DateTime.Now - e.WebsiteSearched > TimeSpan.FromDays(60))
            // Places most likely to employ IT staff first, near before far.
            .OrderBy(e => e.WebsiteSearched.HasValue)
            .ThenBy(e => DateTime.Now - e.Added > TimeSpan.FromDays(3)) // just discovered: look first
            .ThenBy(e => e.Kind switch { EmployerKind.Hospital => 0, EmployerKind.University => 0, EmployerKind.Office => 1, EmployerKind.Factory => 2, _ => 3 })
            .ThenBy(e => e.DistanceKm)
            .Take(opt.MaxWebsiteSearches).ToList();
        var done = 0;
        foreach (var e in todo)
        {
            ct.ThrowIfCancellationRequested();
            progress(new ScanProgress("Siteler", done++, todo.Count, e.Name));
            string? site;
            try { site = await SiteFinder.FindAsync(fetcher, e.Name, PlaceFor(e), ct); }
            catch (SiteFinder.SearchBlockedException ex)
            {
                // Not "no website": leave these unsearched and try again next sweep.
                SetSource("Site arama", false, report.WebsitesFound, "Arama motoru şimdilik yanıt vermiyor: " + ex.Message);
                return;
            }
            e.WebsiteSearched = DateTime.Now;
            if (site is null) continue;
            // Two employers on one domain (branches): keep the site, they are scanned once below.
            e.Website = site; e.WebsiteFrom = "Arama";
            report.WebsitesFound++;
        }
    }

    private string PlaceFor(Employer e) => e.DistanceKm < 12 ? S.HomeName : S.Province;

    // ---------- 3. Company sites ----------

    private async Task<List<Lead>> ScanCompaniesAsync(ScanReport report, ScanOptions opt, CancellationToken ct)
    {
        var due = data.Employers
            .Where(e => !e.Ignored && e.Website.Length > 0 && !SiteFinder.LooksLikeDirectory(e.Website))
            .Where(e => opt.ForceAll || e.LastScanned is null || DateTime.Now - e.LastScanned > RescanAfter(e))
            .GroupBy(e => Text.Domain(e.Website)).Select(g => g.OrderBy(e => e.DistanceKm).First()) // one scan per domain
            .OrderBy(e => e.LastScanned ?? DateTime.MinValue).ToList();

        var leads = new List<Lead>();
        var done = 0;
        await Parallel.ForEachAsync(due, new ParallelOptions { MaxDegreeOfParallelism = opt.Parallel, CancellationToken = ct }, async (e, token) =>
        {
            CareerResult r;
            try
            {
                using var perSite = CancellationTokenSource.CreateLinkedTokenSource(token);
                perSite.CancelAfter(TimeSpan.FromMinutes(2)); // one slow site must not hold the sweep
                r = await Careers.ScanAsync(e, fetcher, S, perSite.Token, judge);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { r = new CareerResult([], e.CareerUrls, e.AcceptsOpenApplication, e.HrEmail, "site çok yavaş"); }
            catch (Exception ex) when (ex is not OperationCanceledException) { r = new CareerResult([], e.CareerUrls, false, "", Text.Cut(ex.Message, 120)); }

            lock (_lock)
            {
                e.LastScanned = DateTime.Now;
                e.CareerUrls = r.CareerUrls;
                e.AcceptsOpenApplication = r.OpenApplication;
                if (r.HrEmail.Length > 0) e.HrEmail = r.HrEmail;
                e.ItJobs = r.Leads.Count(l => l.Score >= S.MinScore);
                if (r.Error.Length > 0 && r.Leads.Count == 0 && r.CareerUrls.Count == 0)
                {
                    e.Failures++; e.LastError = r.Error; report.SitesFailed++;
                    // The domain no longer exists (company changed address): drop it and look the company up again.
                    if (e.Failures >= 2 && HttpFetcher.IsDeadDomain(r.Error))
                    { e.Website = ""; e.WebsiteFrom = ""; e.WebsiteSearched = null; e.CareerUrls.Clear(); e.Failures = 0; e.LastError = "eski site kapanmış, yeniden aranacak"; }
                }
                else { e.Failures = 0; e.LastError = r.Error; }
                foreach (var l in r.Leads) { l.Company = e.Name; l.EmployerId = e.Id; }
                leads.AddRange(r.Leads);
                report.SitesScanned++;
                progress(new ScanProgress("Şirket siteleri", ++done, due.Count, e.Name));
            }
        });
        SetSource("Şirket siteleri", true, leads.Count, $"{report.SitesScanned} site okundu, {report.SitesFailed} açılmadı");
        return leads;
    }

    /// <summary>Career pages are read daily; sites without one every other day; broken sites every two weeks.</summary>
    private static TimeSpan RescanAfter(Employer e) =>
        e.Failures >= 4 ? TimeSpan.FromDays(14)
        : e.CareerUrls.Any(u => Text.NormalizeUrl(u) != Text.NormalizeUrl(e.Website)) ? TimeSpan.FromHours(20)
        : TimeSpan.FromHours(44);

    // ---------- 4. Job boards ----------

    private async Task<List<Lead>> ScanBoardsAsync(ScanReport report, CancellationToken ct)
    {
        var all = new List<Lead>();
        var hiringCompanies = new HashSet<string>();
        var boards = Boards.All.Where(b => !b.NeedsBrowser || fetcher.HasBrowser).ToList();
        foreach (var skipped in Boards.All.Except(boards)) SetSource(skipped.Name, false, 0, "Tarayıcı bileşeni yok");
        var bi = 0;
        foreach (var b in boards)
        {
            ct.ThrowIfCancellationRequested();
            // A board that has refused us three sweeps in a row rests for a week (Indeed): no wasted minutes daily.
            if (data.Sources.FirstOrDefault(x => x.Name == b.Name) is { FailStreak: >= 3, LastRun: { } lr } && DateTime.Now - lr < TimeSpan.FromDays(7)) continue;
            progress(new ScanProgress("İlan siteleri", bi++, boards.Count, b.Name));
            var cards = new Dictionary<string, Lead>();
            var unclear = new HashSet<string>();
            var pagesOk = 0; var pagesFailed = 0; var lastError = "";
            var region = Regions.Of(S);
            var urls = (b.KeywordFree ? b.SearchUrls("", region) : S.BoardKeywords.SelectMany(k => b.SearchUrls(k, region))).Distinct().ToList();
            foreach (var url in urls)
            {
                ct.ThrowIfCancellationRequested();
                var page = b.NeedsBrowser ? await fetcher.BrowserAsync(url, ct) : await fetcher.GetAsync(url, ct);
                if (!page.Ok) { pagesFailed++; lastError = page.Error.Length > 0 ? page.Error : $"HTTP {page.Status}"; continue; }
                pagesOk++;
                foreach (var link in Html.Links(Html.Parse(page.Html), page.Url).Where(l => b.PostingLink.IsMatch(l.Url)))
                {
                    if (Directories.CompanyOnCard(link, S) is { } hiring) hiringCompanies.Add(hiring);
                    var lead = Boards.FromCard(b, link, S, out var needsDetail);
                    if (lead is null || cards.ContainsKey(lead.Id)) continue;
                    cards[lead.Id] = lead;
                    if (needsDetail) unclear.Add(lead.Id);
                }
            }

            // Posting pages: needed when the card had no place; also gives the text that goes to Rota. Kept small.
            var details = cards.Values.OrderByDescending(l => unclear.Contains(l.Id)).ThenByDescending(l => l.Score).Take(30).ToList();
            foreach (var lead in details)
            {
                ct.ThrowIfCancellationRequested();
                if (data.Leads.FirstOrDefault(x => x.Id == lead.Id) is { Snippet.Length: > 0, Logo.Length: > 0 } known && !unclear.Contains(lead.Id))
                { lead.Snippet = known.Snippet; lead.Logo = known.Logo; continue; } // already read on an earlier sweep
                var page = b.NeedsBrowser ? await fetcher.BrowserAsync(lead.Url, ct) : await fetcher.GetAsync(lead.Url, ct);
                if (!Boards.Complete(lead, page, S)) cards.Remove(lead.Id);
            }
            // Cards whose place could not be checked are dropped rather than shown wrongly.
            foreach (var id in unclear) if (cards.TryGetValue(id, out var l) && l.LocationUnclear) cards.Remove(id);

            all.AddRange(cards.Values);
            var ok = pagesOk > 0;
            SetSource(b.Name, ok, cards.Count, ok ? $"{pagesOk} sayfa" + (pagesFailed > 0 ? $", {pagesFailed} açılmadı" : "") : $"Açılmadı: {lastError}");
            if (!ok) report.Problems.Add($"{b.Name}: {lastError}");
        }
        // Every nearby company hiring for anything joins the watch list (its own career page is then read daily).
        foreach (var c in hiringCompanies) AddEmployer(new Found(c, "", "", "İlan sitesi"), "board:" + Text.Hash(Text.Fold(c)), report);
        return all;
    }

    // ---------- 5. Claude ----------

    private async Task ReviewAsync(List<Lead> found, CancellationToken ct)
    {
        var known = data.Leads.ToDictionary(l => l.Id);
        var unsure = found.Where(l => l.AiSaysIt is null && l.Score >= 25 && l.Score < S.MinScore + 15)
            .Where(l => !known.TryGetValue(l.Id, out var k) || k.AiSaysIt is null).Take(60).ToList();
        if (unsure.Count == 0) return;
        progress(new ScanProgress("Claude", 0, unsure.Count, "Belirsiz ilanlar okunuyor…"));
        await judge!.ReviewAsync(unsure, S, ct);
    }

    // ---------- 6. Merge ----------

    private void Merge(List<Lead> found, ScanReport report)
    {
        var byId = data.Leads.ToDictionary(l => l.Id);
        var byKey = data.Leads.GroupBy(Key).ToDictionary(g => g.Key, g => g.First());
        foreach (var l in found.Where(l => l.Score >= 25))
        {
            if (byId.TryGetValue(l.Id, out var old) || byKey.TryGetValue(Key(l), out old) || (old = data.Leads.FirstOrDefault(o => SameJob(o, l))) is not null)
            {
                old.LastSeen = DateTime.Now;
                // Keep every copy's link; the company's own page is the one to open and apply on.
                var url = Text.NormalizeUrl(l.Url);
                if (url != Text.NormalizeUrl(old.Url) && !old.OtherUrls.Any(u => Text.NormalizeUrl(u) == url))
                {
                    if (l.Source.StartsWith("Şirket sitesi") && !old.Source.StartsWith("Şirket sitesi")) { old.OtherUrls.Add(old.Url); old.Url = l.Url; }
                    else old.OtherUrls.Add(l.Url);
                }
                if (old.Location.Length == 0) old.Location = l.Location;
                if (old.Company.Length == 0) old.Company = l.Company;
                old.Posted ??= l.Posted;
                if (l.Snippet.Length > old.Snippet.Length) old.Snippet = l.Snippet;
                if (l.Logo.Length > 0) old.Logo = l.Logo;
                if (old.AiSaysIt is null && l.AiSaysIt is not null) { old.AiSaysIt = l.AiSaysIt; old.AiNote = l.AiNote; old.Score = l.Score; }
                else if (old.AiSaysIt is null) old.Score = l.Score;
                if (!old.Source.Contains(l.Source)) old.Source += ", " + l.Source;
                old.Unsure &= l.Unsure; // seen clearly elsewhere (a board, its detail page): a real job
                continue;
            }
            l.State = LeadState.New;
            data.Leads.Add(l);
            byId[l.Id] = l; byKey[Key(l)] = l;
            if (l.Score >= S.MinScore && !l.Unsure) report.NewLeads.Add(l);
            AddEmployerFromBoard(l, report);
        }
        // Housekeeping: drop dismissed leads after 90 days and silent unread ones after 60.
        data.Leads.RemoveAll(l => (l.State == LeadState.Dismissed && DateTime.Now - l.LastSeen > TimeSpan.FromDays(90))
                                  || (l.State is LeadState.New or LeadState.Seen && DateTime.Now - l.LastSeen > TimeSpan.FromDays(60)));
    }

    /// <summary>
    /// Re-checks saved, untouched leads with today's rules, so a rule fix also cleans what earlier sweeps stored.
    /// Leads the user saved, sent to Rota or Claude confirmed are never removed.
    /// </summary>
    public static int Revalidate(AvData data)
    {
        var s = data.Settings;
        if (SiteFinder.PlaceWords.Count == 0)
            SiteFinder.PlaceWords = [.. s.Places.Append(s.Province).Append(s.HomeName).SelectMany(p => Text.Fold(p).Split(' ', StringSplitOptions.RemoveEmptyEntries))];
        // Copies stored by earlier sweeps fold into the first one; the strongest mark the user set wins.
        static int Weight(LeadState st) => st switch { LeadState.SentToRota => 4, LeadState.Saved => 3, LeadState.Dismissed => 2, LeadState.Seen => 1, _ => 0 };
        var kept = new List<Lead>();
        var folded = 0;
        foreach (var l in data.Leads.OrderBy(l => l.FirstSeen).ToList())
        {
            if (kept.FirstOrDefault(k => SameJob(k, l)) is not { } k) { kept.Add(l); continue; }
            if (Weight(l.State) > Weight(k.State)) k.State = l.State;
            foreach (var u in l.OtherUrls.Prepend(l.Url)) if (u != k.Url && !k.OtherUrls.Contains(u)) k.OtherUrls.Add(u);
            foreach (var src in l.Source.Split(", ")) if (!k.Source.Contains(src)) k.Source += ", " + src;
            k.LastSeen = l.LastSeen > k.LastSeen ? l.LastSeen : k.LastSeen;
            data.Leads.Remove(l); folded++;
        }
        var sites = data.Employers.Where(e => e.Website.Length > 0).GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First());
        // A company-site lead must live on the company's own domain or its hiring system, not on a job aggregator.
        foreach (var e in data.Employers)
        {
            e.CareerUrls.RemoveAll(Careers.IsBoardOrSocial);
            if (e.Website.Length > 0 && SiteFinder.LooksLikeDirectory(e.Website)) { e.Website = ""; e.CareerUrls.Clear(); } // a parked or listing site, not the firm's
        }
        bool Foreign(Lead l) => l.Source.StartsWith("Şirket sitesi") && (Careers.IsBoardOrSocial(l.Url) || sites.TryGetValue(l.EmployerId, out var w)
                                && !Careers.SameSite(l.Url, w.Website) && !Careers.IsAts(l.Url) && !w.CareerUrls.Any(c => Text.Host(c) == Text.Host(l.Url)));
        // Site chrome stored as a summary: when 3+ leads of one source start with the same words, that is the site's menu.
        foreach (var g in data.Leads.Where(l => l.Snippet.Length > 40).GroupBy(l => l.Source.Split(',')[0] + "|" + Text.Squash(l.Snippet)[..Math.Min(40, Text.Squash(l.Snippet).Length)]).Where(g => g.Count() >= 3))
            foreach (var l in g) l.Snippet = "";

        // Global group lists: five or more untouched site leads of one employer, none naming a nearby place.
        var global = data.Leads.Where(l => l.Source.StartsWith("Şirket sitesi") && l.State is LeadState.New or LeadState.Seen)
            .GroupBy(l => l.EmployerId).Where(g => g.Count() >= 5 && g.All(l => Classifier.NearPlace(l.Location, s) is null && !l.Remote))
            .Select(g => g.Key).ToHashSet();
        return data.Leads.RemoveAll(l => l.State is LeadState.New or LeadState.Seen && l.AiSaysIt != true && (
            (global.Contains(l.EmployerId) && l.Source.StartsWith("Şirket sitesi")) ||
            Foreign(l) || Classifier.IsForDisabled($"{l.Title} {l.Company} {l.Snippet}") ||
            Careers.IsListingName(l.Title) || (l.Source.StartsWith("Şirket sitesi") && Careers.IsServicePage(l.Url))
            || (l.Source.StartsWith("Şirket sitesi") && !l.Remote && Classifier.NearPlace(l.Location, s) is null && Careers.NamesAbroad(l.Title + " " + l.Url))
            || (l.Source.StartsWith("Şirket sitesi") && !l.Remote && Classifier.NearPlace(l.Location, s) is null
                && sites.TryGetValue(l.EmployerId, out var ws) && !Careers.SameSite(l.Url, ws.Website) && !Careers.IsAts(l.Url))
            || (l.Source.StartsWith("Şirket sitesi") && !l.Reasons.Contains("Claude okudu") && !Careers.LooksLikeJobTitle(l.Title))
            || Classifier.Score(l.Title, null, s).Score < 25));
    }

    /// <summary>
    /// Same job from two places ("Acme" on a board, "Acme International Hospital" on its own site):
    /// the company's first distinctive word plus the title.
    /// </summary>
    /// <summary>
    /// The same job seen again under another link or a slightly different title (a repost, another board, a district added in brackets):
    /// same company and nearly the same title words. Marks the user set on the first copy then hold for the copy too.
    /// </summary>
    public static bool SameJob(Lead a, Lead b)
    {
        var ca = SiteFinder.NameTokens(a.Company).FirstOrDefault() ?? "";
        var cb = SiteFinder.NameTokens(b.Company).FirstOrDefault() ?? "";
        if (ca.Length == 0 || ca != cb) return false;
        var ta = TitleWords(a.Title); var tb = TitleWords(b.Title);
        if (ta.Count == 0 || tb.Count == 0) return false;
        var common = ta.Intersect(tb).Count();
        return common == Math.Min(ta.Count, tb.Count) && common >= Math.Max(1, Math.Max(ta.Count, tb.Count) - 1)
               || (double)common / ta.Union(tb).Count() >= 0.8;
    }

    private static readonly HashSet<string> TitleNoise = ["acil", "aranıyor", "araniyor", "ilani", "ilan", "alimi", "alinacaktir", "personel", "eleman", "bay", "bayan", "tam", "zamanli", "yeni", "kadrolu"];

    private static HashSet<string> TitleWords(string title)
    {
        var t = System.Text.RegularExpressions.Regex.Replace(Text.Fold(title), @"\(.*?\)|\[.*?\]", " ");
        return t.Split([' ', '-', '/', ',', '–', '|', '.'], StringSplitOptions.RemoveEmptyEntries)
                .Where(w => w.Length > 1 && !TitleNoise.Contains(w) && !SiteFinder.PlaceWords.Contains(w)).ToHashSet();
    }

    private static string Key(Lead l) =>
        (SiteFinder.NameTokens(l.Company).FirstOrDefault() ?? Text.Fold(l.Company).Trim()) + "|" + Text.Fold(l.Title).Trim();

    /// <summary>A nearby company that posts on a board joins the company list, so its own site is watched too.</summary>
    private void AddEmployerFromBoard(Lead l, ScanReport report)
    {
        if (l.Source == "Şirket sitesi" || l.Remote || l.Company.Length < 3 || Classifier.NearPlace(l.Location, S) is null) return;
        var key = Text.Fold(l.Company).Trim();
        if (data.Employers.Any(e => Text.Fold(e.Name).Trim() == key)) return;
        // Staffing agencies post for others; their own site will not list the job.
        if (key.Contains("insan kaynak") || key.Contains("danismanlik") || key.Contains("istihdam")) return;
        data.Employers.Add(new Employer { Id = "web:" + Text.Hash(key), Name = l.Company, Kind = EmployerKind.Other, Added = DateTime.Now, WebsiteFrom = "" });
        report.NewEmployers++;
    }

    private void SetSource(string name, bool ok, int found, string note)
    {
        lock (_lock)
        {
            var s = data.Sources.FirstOrDefault(x => x.Name == name);
            if (s is null) data.Sources.Add(s = new SourceStatus { Name = name });
            s.LastRun = DateTime.Now; s.Ok = ok; s.Found = found; s.Note = note;
            s.FailStreak = ok ? 0 : s.FailStreak + 1;
            if (s.FailStreak >= 3) s.Note += " · bir hafta dinlendiriliyor";
        }
    }
}
