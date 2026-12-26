using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rota.Core;
using Rota.Discover;
using static Rota.Ui;

namespace Rota;

/// <summary>The Find jobs page: the sweep, the jobs it found, the workplaces it watches and how each source did.</summary>
public partial class MainWindow
{
    private CancellationTokenSource? _findCts;
    private bool _findReady;

    private void InitFind()
    {
        FindLeadsTab.Content = T("Jobs", "İlanlar");
        FindCompaniesTab.Content = T("Workplaces", "Şirketler");
        FindSourcesTab.Content = T("Sources", "Kaynaklar");
        FindScanLabel.Text = T("Search now", "Şimdi ara");
        FindStop.Content = T("Stop", "Durdur");
        FindSettingsButton.ToolTip = T("Region, field and daily search", "Bölge, meslek ve günlük arama");
        AutomationSet(FindSettingsButton, T("Find jobs settings", "İlan Bul ayarları"));
        FindRemote.Content = T("Include remote", "Uzaktan çalışma da");
        AutomationSet(FindSearch, T("Filter jobs", "İlanlarda ara"));
        FindFilter.ItemsSource = new[] { T("To look at", "Bakılacaklar"), T("Starred", "Yıldızlılar"), T("New since last look", "Yeni gelenler"), T("Saved to Rota", "Rota'ya eklenenler"), T("Hidden", "Gizlenenler") };
        FindSetupButton.Content = T("Choose region and field", "Bölge ve meslek seç");
        CompanyFilter.ItemsSource = new[] { T("With open jobs", "İlanı olanlar"), T("All workplaces", "Tüm kurumlar"), T("With a careers page", "Kariyer sayfası olanlar"), T("No website found", "Sitesi bulunamayanlar"), T("Hidden", "Gizlenenler") };
        AutomationSet(CompanySearch, T("Filter workplaces", "Kurumlarda ara"));
        CmSite.Header = T("Open website", "Sitesini aç");
        CmCareers.Header = T("Open careers page", "Kariyer sayfasını aç");
        CmEmail.Header = T("Copy HR e-mail", "İK e-postasını kopyala");
        CmHide.Header = T("Hide / show", "Gizle / göster");
        string[] heads = [T("Workplace", "Kurum"), T("Type", "Tür"), "km", T("Website", "Site"), T("Careers", "Kariyer"), T("Jobs", "İlan"), T("HR e-mail", "İK e-posta"), T("Checked", "Bakıldı"), T("Note", "Not")];
        for (var i = 0; i < heads.Length; i++) CompanyColumns.Columns[i].Header = heads[i];
        SourcesIntro.Text = T("Where Find jobs looks. A source that keeps failing rests for a week and then tries again by itself.",
                              "İlan Bul'un baktığı yerler. Sürekli hata veren bir kaynak bir hafta dinlenir, sonra kendiliğinden yeniden dener.");

        Finder.Load();
        if (!_s.IsDemo) DailyFind.Ensure(Finder.Data.Settings);
        FindFilter.SelectedIndex = 0;
        CompanyFilter.SelectedIndex = 0;
        FindRemote.IsChecked = Finder.Data.Settings.ShowRemote;
        Finder.Changed += () => Dispatcher.BeginInvoke(RenderFind);
        _findReady = true;
        RenderFind();
    }

    /// <summary>Redraws everything; brushes taken from the theme are read again (used after a theme change).</summary>
    internal void Refresh() { Render(); RenderFind(); }

    private string FindSubtitle()
    {
        var d = Finder.Data;
        if (!d.Settings.SetupDone) return T("Postings near you, from company sites and job boards.", "Yakınındaki ilanlar: şirket sitelerinden ve ilan sitelerinden.");
        var place = d.Settings.HomeName.Length > 0 ? d.Settings.HomeName : d.Settings.Province;
        var when = d.LastScan is { } t ? T($"last search {Ago(t)}", $"son arama {Ago(t)}") : T("not searched yet", "henüz aranmadı");
        return T($"{place} · {d.Employers.Count(e => !e.Ignored):N0} workplaces watched · {when}",
                 $"{place} · {d.Employers.Count(e => !e.Ignored):N0} kurum izleniyor · {when}");
    }

    private static string Ago(DateTime t)
    {
        var h = (DateTime.Now - t).TotalHours;
        return h < 1 ? T("just now", "az önce") : h < 24 ? T($"{(int)h} h ago", $"{(int)h} saat önce") : T($"{(int)(h / 24)} days ago", $"{(int)(h / 24)} gün önce");
    }

    // ───────────── Rendering ─────────────

    private void RenderFind()
    {
        if (!_findReady) return;
        var d = Finder.Data;
        var set = d.Settings;
        var setup = set.SetupDone;
        FindScan.IsEnabled = setup && !Finder.Busy;
        FindFilters.Visibility = setup && FindLeadsTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed; // the jobs filters belong to the jobs tab only
        if (!Finder.Busy) FindStatus.Text = Finder.OtherProcessScanning() ? T("A search is running in the background…", "Arka planda arama sürüyor…") : "";

        // Jobs
        var q = FindSearch.Text.Trim();
        var all = d.Leads.Where(l => l.Score >= set.MinScore || l.AiSaysIt == true).ToList();
        var shown = FindFilter.SelectedIndex switch
        {
            1 => d.Leads.Where(l => l.State == LeadState.Saved),
            2 => all.Where(l => l.State == LeadState.New),
            3 => all.Where(l => l.State == LeadState.SentToRota || Finder.InRota(l, _s.Apps) is not null),
            4 => d.Leads.Where(l => l.State == LeadState.Dismissed),
            _ => all.Where(l => l.State is not LeadState.Dismissed),
        };
        if (FindRemote.IsChecked != true) shown = shown.Where(l => !l.Remote);
        if (q.Length > 0) shown = shown.Where(l => l.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase) || l.Company.Contains(q, StringComparison.CurrentCultureIgnoreCase));
        var list = shown.OrderByDescending(l => l.State == LeadState.Saved).ThenBy(l => l.Unsure).ThenByDescending(l => l.State == LeadState.New).ThenByDescending(l => Finder.Match(l).Total).ThenByDescending(l => l.FirstSeen)
                        .Select(l => new LeadVm(l, Finder.InRota(l, _s.Apps), Logos.For(l, d))).ToList();
        FindList.ItemsSource = list;

        FindEmpty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        FindSetupButton.Visibility = setup ? Visibility.Collapsed : Visibility.Visible;
        (FindEmptyTitle.Text, FindEmptyText.Text) =
            !setup ? (T("Tell Find jobs where and what to look for", "İlan Bul'a nerede ve ne arayacağını söyle"),
                      T("Pick your province and the kinds of work you want. It then lists workplaces around you, finds their career pages and checks the job boards — every day if you like.",
                        "İlini ve istediğin işleri seç. Çevrendeki kurumları listeler, kariyer sayfalarını bulur ve ilan sitelerine bakar; istersen her gün."))
            : d.LastScan is null ? (T("Ready for the first search", "İlk aramaya hazır"),
                      T("The first one takes a while: it builds the list of workplaces around you. Later searches only look at what changed.",
                        "İlki biraz sürer: çevrendeki kurumların listesini çıkarır. Sonraki aramalar yalnız değişenlere bakar."))
            : (T("Nothing here right now", "Şu an burada bir şey yok"),
               T("New postings appear here as soon as a search finds them.", "Yeni ilanlar bir arama onları bulur bulmaz burada görünür."));

        // Workplaces
        var cq = CompanySearch.Text.Trim();
        // Typing a name searches every workplace: "with open jobs" must not hide the one being looked for.
        var filter = CompanyFilter.SelectedIndex == 0 && cq.Length > 0 ? 1 : CompanyFilter.SelectedIndex;
        var emps = (filter switch
        {
            1 => d.Employers.Where(e => !e.Ignored),
            2 => d.Employers.Where(e => !e.Ignored && e.CareerUrls.Count > 0),
            3 => d.Employers.Where(e => !e.Ignored && e.Website.Length == 0),
            4 => d.Employers.Where(e => e.Ignored),
            _ => d.Employers.Where(e => !e.Ignored && e.ItJobs > 0),
        }).Where(e => cq.Length == 0 || e.Name.Contains(cq, StringComparison.CurrentCultureIgnoreCase)).OrderByDescending(e => e.ItJobs).ThenBy(e => e.DistanceKm).ToList();
        CompanyList.ItemsSource = emps.Select(e => new CompanyVm(e)).ToList();
        CompanyCount.Text = T($"{emps.Count:N0} shown", $"{emps.Count:N0} kurum");

        // Sources
        SourceList.ItemsSource = d.Sources.OrderBy(s => s.Name).Select(s => new SourceVm(s)).ToList();
        SourcesOut.Text = T($"Workplace sites: {d.Employers.Count(e => e.LastScanned is not null):N0} checked, {d.Employers.Count(e => e.CareerUrls.Count > 0):N0} with a careers page.",
                            $"Kurum siteleri: {d.Employers.Count(e => e.LastScanned is not null):N0} tanesine bakıldı, {d.Employers.Count(e => e.CareerUrls.Count > 0):N0} tanesinde kariyer sayfası var.");

        if (FindTab.IsChecked == true) PageSub.Text = FindSubtitle();
        UpdateHint();
    }

    // ───────────── Events ─────────────

    private void OnFindSub(object sender, RoutedEventArgs e)
    {
        if (FindLeadsPane is null) return;
        FindLeadsPane.Visibility = FindLeadsTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        FindFilters.Visibility = FindLeadsTab.IsChecked == true && Finder.Data.Settings.SetupDone ? Visibility.Visible : Visibility.Collapsed;
        FindCompaniesPane.Visibility = FindCompaniesTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        FindSourcesPane.Visibility = FindSourcesTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnFindFilter(object sender, RoutedEventArgs e)
    {
        if (!_findReady) return;
        if (sender == FindRemote) { Finder.Data.Settings.ShowRemote = FindRemote.IsChecked == true; Finder.Save(); return; }
        RenderFind();
    }

    private void OnCompanyFilter(object sender, RoutedEventArgs e) => RenderFind();

    private async void OnFindScan(object sender, RoutedEventArgs e)
    {
        if (Finder.Busy) return;
        if (Finder.OtherProcessScanning())
        {
            FindStatus.Text = T("A search is already running in the background.", "Arka planda zaten bir arama sürüyor.");
            return;
        }
        _findCts = new CancellationTokenSource();
        FindScan.IsEnabled = false;
        FindStop.Visibility = Visibility.Visible;
        FindProgress.Visibility = Visibility.Visible;
        FindProgress.IsIndeterminate = true;
        FindStatus.Text = T("Starting…", "Başlıyor…");
        try
        {
            Finder.RefreshFit(_s.Current.Cvs);
            var report = await Finder.ScanAsync(p => Dispatcher.BeginInvoke(() =>
            {
                FindStatus.Text = p.Total > 0 ? $"{p.Step} · {p.Done}/{p.Total}" : p.Step;
                FindProgress.IsIndeterminate = p.Total == 0;
                if (p.Total > 0) { FindProgress.Maximum = p.Total; FindProgress.Value = p.Done; }
            }), _findCts.Token);
            Finder.RefreshFit(_s.Current.Cvs);
            Finder.Save();
            if (report is { Cancelled: false } && !_s.IsDemo) await Finder.CheckSavedAsync(_s, _findCts.Token);
            FindStatus.Text = report is null ? T("A search is already running in the background.", "Arka planda zaten bir arama sürüyor.")
                : report.Cancelled ? T("Stopped. What was found so far is kept.", "Durduruldu. O ana kadar bulunanlar saklandı.")
                : T($"Done: {Plural(report.NewLeads.Count, "new job", "new jobs")}, {report.NewEmployers} new workplaces.",
                    $"Bitti: {report.NewLeads.Count} yeni ilan, {report.NewEmployers} yeni kurum.");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Finder.Log("Arama hatası: " + ex);
            FindStatus.Text = T("The search stopped with an error. Try again in a while.", "Arama bir hatayla durdu. Biraz sonra yeniden dene.");
        }
        finally
        {
            _findCts.Dispose(); _findCts = null;
            FindStop.Visibility = Visibility.Collapsed;
            FindProgress.Visibility = Visibility.Collapsed;
            var status = FindStatus.Text;
            RenderFind();
            FindStatus.Text = status;
        }
    }

    private void OnFindStop(object sender, RoutedEventArgs e)
    {
        _findCts?.Cancel();
        FindStatus.Text = T("Stopping…", "Durduruluyor…");
    }

    private void OnFindSetup(object sender, RoutedEventArgs e)
    {
        if (Finder.Busy) return;
        if (new FinderSetupWindow(!Finder.Data.Settings.SetupDone) { Owner = this }.ShowDialog() == true) RenderFind();
    }

    private void OnFindSettings(object sender, RoutedEventArgs e)
    {
        var set = Finder.Data.Settings;
        var menu = new ContextMenu { PlacementTarget = FindSettingsButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        var region = new MenuItem { Header = T("Region and field…", "Bölge ve meslek…"), IsEnabled = !Finder.Busy };
        region.Click += OnFindSetup;
        var daily = new MenuItem { Header = T($"Search every day ({set.DailyScanHour:00}:00)", $"Her gün kendiliğinden ara ({set.DailyScanHour:00}:00)"), IsCheckable = true, IsChecked = set.DailyScan, IsEnabled = set.SetupDone };
        daily.ToolTip = T("If the PC is off at that hour, the search runs as soon as it is back on.", "Bilgisayar o saatte kapalıysa, açıldığında kısa süre içinde yapılır.");
        daily.Click += (_, _) => { set.DailyScan = daily.IsChecked; Finder.Save(); DailyFind.Ensure(set); };
        var log = new MenuItem { Header = T("Open search log", "Arama kaydını aç") };
        log.Click += (_, _) => Finder.OpenFile(System.IO.Path.Combine(State.DataFolder, "find-log.txt"));
        menu.Items.Add(region);
        menu.Items.Add(daily);
        menu.Items.Add(new Separator());
        menu.Items.Add(log);
        menu.IsOpen = true;
    }

    private void OnLeadOpen(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is not LeadVm vm) return;
        Finder.OpenUrl(vm.L.Url);
        if (vm.L.State == LeadState.New) { vm.L.State = LeadState.Seen; Finder.Save(); }
    }

    private void OnLeadHide(object sender, RoutedEventArgs e)
    {
        e.Handled = true; // a button on the card: the card itself must not open the posting too
        if (((FrameworkElement)sender).Tag is not LeadVm vm) return;
        vm.L.State = vm.L.State == LeadState.Dismissed ? LeadState.Seen : LeadState.Dismissed;
        Finder.Save();
    }

    private void OnLeadStar(object sender, RoutedEventArgs e)
    {
        e.Handled = true; // a button on the card: the card itself must not open the posting too
        if (((FrameworkElement)sender).Tag is not LeadVm vm) return;
        vm.L.State = vm.L.State == LeadState.Saved ? LeadState.Seen : LeadState.Saved;
        Finder.Save();
    }

    private void OnLeadSave(object sender, RoutedEventArgs e)
    {
        e.Handled = true; // a button on the card: the card itself must not open the posting too
        if (((FrameworkElement)sender).Tag is not LeadVm vm || vm.Stage is not null) return;
        // Already in the list under the same company and role (added by hand, or from another board): link, don't double.
        if (Matching.Find(_s.Apps, vm.L.Company, vm.L.Title).FirstOrDefault(d => d.SameRole) is { } dup)
        {
            if (Dialog.Show(this, T($"{dup.Earlier.Company} – {dup.Earlier.Role} is already in your list. Add it again?",
                                    $"{dup.Earlier.Company} – {dup.Earlier.Role} zaten listende. Yine de ayrıca eklensin mi?"),
                            "Rota", MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            { vm.L.State = LeadState.SentToRota; Finder.Save(); return; }
        }
        _s.Add(Finder.ToApplication(vm.L, _s.Current.Cvs));
        vm.L.State = LeadState.SentToRota;
        Finder.Save();
    }

    private Employer? SelectedCompany => (CompanyList.SelectedItem as CompanyVm)?.E;

    private void OnCompanyOpen(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (SelectedCompany is { } c) Finder.OpenUrl(c.CareerUrls.FirstOrDefault() ?? c.Website);
    }

    private void OnCompanySite(object sender, RoutedEventArgs e) { if (SelectedCompany is { } c) Finder.OpenUrl(c.Website); }
    private void OnCompanyCareers(object sender, RoutedEventArgs e) { if (SelectedCompany is { } c) Finder.OpenUrl(c.CareerUrls.FirstOrDefault() ?? ""); }
    private void OnCompanyEmail(object sender, RoutedEventArgs e) { if (SelectedCompany is { HrEmail.Length: > 0 } c) Clipboard.SetText(c.HrEmail); }

    private void OnCompanyHide(object sender, RoutedEventArgs e)
    {
        if (SelectedCompany is not { } c) return;
        c.Ignored = !c.Ignored;
        Finder.Save();
    }

    // ───────────── View models ─────────────

    public sealed class LeadVm(Lead l, Stage? stage, ImageSource? logo)
    {
        public Lead L { get; } = l;
        public Stage? Stage { get; } = stage;
        public ImageSource? Logo { get; } = logo;
        public Visibility LogoVisible => Logo is null ? Visibility.Collapsed : Visibility.Visible;
        public string Initial => L.Company.Trim() is { Length: > 0 } c ? char.ToUpper(c[0], CultureInfo.CurrentCulture).ToString() : "•";
        public string Line => string.Join("  ·  ", new[] { L.Company, L.Remote ? T("Remote", "Uzaktan") : L.Location, L.Source, Seen }.Where(s => s.Length > 0));
        private string Seen => (DateTime.Now - L.FirstSeen).TotalDays < 1 ? T("today", "bugün") : T($"{(int)(DateTime.Now - L.FirstSeen).TotalDays} days ago", $"{(int)(DateTime.Now - L.FirstSeen).TotalDays} gün önce");
        public Visibility NewVisible => L.State == LeadState.New ? Visibility.Visible : Visibility.Collapsed;
        public string NewText => T("New", "Yeni");
        public Visibility FitVisible => Visibility.Visible;
        public string FitText => T($"Fit %{Finder.Match(L).Total}", $"Uyum %{Finder.Match(L).Total}");
        public string FitTip => Finder.Match(L) is var m && m.Cv is { } cv
            ? T($"Your choices: %{m.Choice} · your CV: %{cv}. The CV only raises it.", $"Seçimlerine göre %{m.Choice} · CV'ne göre %{cv}. CV yalnız yükseltir, düşürmez.")
            : T($"From your choices in setup: %{m.Choice}.", $"Kurulumdaki seçimlerine göre %{m.Choice}.");
        public Visibility UnsureVisible => L.Unsure && L.State is LeadState.New or LeadState.Seen ? Visibility.Visible : Visibility.Collapsed;
        public string UnsureText => T("Maybe not a job", "Emin değil");
        public string UnsureTip => T("Read off the company's page with no apply button or requirements. Hide it if it is not a job: after two, Rota stops guessing on that page.",
            "Şirketin sayfasından okundu ama başvuru ya da aranan nitelik yok. İlan değilse gizle: aynı sayfadan iki kez gizlersen Rota o sayfada tahmin yapmayı bırakır.");
        public Visibility RotaVisible => Stage is null ? Visibility.Collapsed : Visibility.Visible;
        public string RotaText => Stage is { } s ? T("In Rota · ", "Rota'da · ") + StageText(s) : "";
        public List<string> Reasons => L.Reasons.Take(3).ToList();
        public string Note => L.AiNote.Length > 0 ? L.AiNote : L.Snippet;
        public Visibility NoteVisible => Note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        public Visibility SaveVisible => Stage is null && L.State != LeadState.Dismissed ? Visibility.Visible : Visibility.Collapsed;
        public string SaveText => T("Add to Rota", "Rota'ya ekle");
        public string HideGlyph => L.State == LeadState.Dismissed ? "\uE7A7" : "\uE711";
        public string HideTip => L.State == LeadState.Dismissed ? T("Show again", "Geri getir") : T("Not for me", "Bana göre değil");
        public string StarGlyph => L.State == LeadState.Saved ? "\uE735" : "\uE734";
        public Brush StarBrush => L.State == LeadState.Saved ? Res("Accent", "#B9A3FF") : Secondary;
        public string StarTip => L.State == LeadState.Saved ? T("Remove star", "Yıldızı kaldır") : T("Star", "Yıldızla");
        public string OpenTip => T("Open the posting", "İlanı aç");
    }

    public sealed class CompanyVm(Employer e)
    {
        public Employer E { get; } = e;
        public string Name => E.Name;
        public string Kind => E.Kind switch
        {
            EmployerKind.Factory => T("Factory", "Fabrika"), EmployerKind.Hospital => T("Hospital", "Hastane"),
            EmployerKind.University => T("School", "Okul"), EmployerKind.Office => T("Office", "Ofis"), _ => T("Other", "Diğer"),
        };
        public string Distance => E.DistanceKm > 0 ? E.DistanceKm.ToString("0", CultureInfo.CurrentCulture) : "";
        public string Site => Text.Domain(E.Website);
        public string Careers => E.CareerUrls.Count > 0 ? T("yes", "var") : "";
        public string Jobs => E.ItJobs > 0 ? E.ItJobs.ToString(CultureInfo.CurrentCulture) : "";
        public string Email => E.HrEmail;
        public string Scanned => E.LastScanned?.ToString("d MMM HH:mm", CultureInfo.CurrentCulture) ?? "";
        public string Note => E.LastError;
    }

    public sealed class SourceVm(SourceStatus s)
    {
        public string Name => s.Name;
        public string Note => s.Note.Length > 0 ? s.Note : s.Ok ? T($"{s.Found} postings last time", $"son seferde {s.Found} ilan") : "";
        public string When => s.LastRun is { } t ? Ago(t) : "";
        public string Glyph => s.LastRun is null ? "\uE916" : s.Ok ? "\uE73E" : "\uE7BA";
        public Brush Brush => s.LastRun is null ? Secondary : s.Ok ? Success : Caution;
    }
}
