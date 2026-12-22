using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Rota.Core;
using static Rota.Ui;

namespace Rota;

public partial class MainWindow : Window
{
    private readonly State _s;

    internal MainWindow(State state, string? view)
    {
        _s = state;
        InitializeComponent();
        ApplyTexts();
        _s.Changed += Render;
        InitFind();
        WatchSuggestions();
        Render();
        switch (view)
        {
            case "board": BoardTab.IsChecked = true; break;
            case "list": ListTab.IsChecked = true; break;
            case "insights": InsightsTab.IsChecked = true; break;
            case "find": FindTab.IsChecked = true; break;
        }
        PreviewKeyDown += OnKeys;

        // Screenshot helpers: --open <company> [tab] opens an application, --add opens the add dialog.
        var args = Environment.GetCommandLineArgs();
        var oi = Array.IndexOf(args, "--open");
        ContentRendered += (_, _) =>
        {
            if (oi > 0 && oi + 1 < args.Length && _s.Apps.FirstOrDefault(a => a.Company.StartsWith(args[oi + 1], StringComparison.OrdinalIgnoreCase)) is { } app)
                Open(app, oi + 2 < args.Length && int.TryParse(args[oi + 2], out var t) ? t : 0);
            else if (args.Contains("--add")) OnAdd(this, new RoutedEventArgs());
            else if (args.Contains("--settings")) OnSettings(this, new RoutedEventArgs());
            else if (args.Contains("--find-setup")) new FinderSetupWindow(false) { Owner = this }.ShowDialog();
        };
    }

    private void ApplyTexts()
    {
        TodayTab.Content = T("Today", "Bugün");
        BoardTab.Content = T("Board", "Pano");
        ListTab.Content = T("List", "Liste");
        InsightsTab.Content = T("Insights", "İçgörüler");
        FindTab.Content = T("Find jobs", "İlan Bul");
        DiscoverTab.Content = T("Discover", "Keşfet");
        SettingsNav.Content = T("Settings", "Ayarlar");
        FindTab.ToolTip = "Ctrl+5"; DiscoverTab.ToolTip = "Ctrl+6";
        TodayTab.ToolTip = "Ctrl+1"; BoardTab.ToolTip = "Ctrl+2"; ListTab.ToolTip = "Ctrl+3"; InsightsTab.ToolTip = "Ctrl+4";
        SearchHint.Text = T("Search applications", "Başvurularda ara");
        AutomationSet(Search, T("Search applications", "Başvurularda ara"));
        AddLabel.Text = T("Add", "Ekle");
        AddButton.ToolTip = T("Add an application (Ctrl+N)", "Başvuru ekle (Ctrl+N)");
        AutomationSet(AddButton, T("Add application", "Başvuru ekle"));
        SettingsButton.ToolTip = T("Settings and CVs", "Ayarlar ve CV'ler");
        AutomationSet(SettingsButton, T("Settings", "Ayarlar"));

        DemoText.Text = T("You're looking at sample data. Nothing here is saved, and it never mixes with your own applications.",
                          "Örnek verilere bakıyorsun. Burada hiçbir şey kaydedilmez ve kendi başvurularına asla karışmaz.");
        DemoExit.Content = T("Leave sample mode", "Örnek moddan çık");

        WelcomeTitle.Text = T("Welcome to Rota", "Rota'ya hoş geldin");
        WelcomeText.Text = T("Keep your whole job search in one calm place. Rota tells you what to do next — when to follow up, what to prepare, which postings fit you best.",
                             "Tüm iş arayışını tek ve sakin bir yerde tut. Rota sıradaki adımı söyler: ne zaman takip edeceğini, neye hazırlanacağını, hangi ilanın sana en uygun olduğunu.");
        WelcomeAdd.Content = T("Add your first application", "İlk başvurunu ekle");
        WelcomeDemo.Content = T("Try with sample data", "Örnek veriyle dene");
        WelcomeImport.Content = T("Import from Başvuru Takip", "Başvuru Takip'ten içe aktar");
        WelcomePrivacy.Text = T("Your data stays on this computer. No account, no cloud, no tracking.",
                                "Verilerin yalnız bu bilgisayarda kalır. Hesap yok, bulut yok, takip yok.");
        WelcomeTiles.Children.Clear();
        WelcomeTiles.Children.Add(Tile("", T("Paste a link", "Bağlantıyı yapıştır"), T("Company, role, location and deadline fill themselves in.", "Şirket, pozisyon, konum ve son tarih kendiliğinden dolar.")));
        WelcomeTiles.Children.Add(Tile("", T("Never miss a follow-up", "Takibi kaçırma"), T("Reminders timed from real reply data — and later from yours.", "Gerçek yanıt verilerine, zamanla da seninkilere göre zamanlanmış hatırlatmalar.")));
        WelcomeTiles.Children.Add(Tile("", T("See what works", "Neyin işe yaradığını gör"), T("Fit scores, missing keywords and which channels get replies.", "Uyum skoru, eksik anahtar kelimeler ve hangi kanalın yanıt aldığı.")));

        HRole.Text = T("Company / role", "Şirket / pozisyon");
        HStage.Text = T("Stage", "Aşama");
        HSource.Text = T("Source", "Kaynak");
        HApplied.Text = T("Applied", "Başvuru");
        HFit.Text = T("Fit", "Uyum");
        HNext.Text = T("Next step", "Sonraki adım");

        InsightsTitle.Text = T("Insights", "İçgörüler");
        InsightsSub.Text = T("What's working, from your own history. Computed on this computer.", "Neyin işe yaradığı, kendi geçmişinden. Bu bilgisayarda hesaplanır.");
        FunnelTitle.Text = T("Funnel", "Huni");
        SourceTitle.Text = T("Reply rate by source", "Kaynağa göre yanıt oranı");
        OffersTitle.Text = T("Offers side by side", "Teklifler yan yana");
        AllClearTitle.Text = T("Nothing needs you today.", "Bugün seni bekleyen bir şey yok.");
        AllClearText.Text = T("Rota will bring the next follow-up here when it's due.", "Sıradaki takip zamanı gelince Rota onu buraya getirir.");
    }

    private static void AutomationSet(DependencyObject o, string name) => System.Windows.Automation.AutomationProperties.SetName(o, name);

    private static Border Tile(string glyph, string title, string text)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 20, Foreground = Res("Accent", "#005FB8") });
        sp.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 4) });
        sp.Children.Add(new TextBlock { Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = Secondary });
        var b = new Border { Child = sp, Padding = new Thickness(18, 16, 18, 16), Margin = new Thickness(6) };
        b.SetResourceReference(StyleProperty, "Card");
        return b;
    }

    // ───────────── Rendering ─────────────

    private void Render()
    {
        var empty = _s.Apps.Count == 0;
        DemoBar.Visibility = _s.IsDemo ? Visibility.Visible : Visibility.Collapsed;
        Tabs.Visibility = Visibility.Visible; // the rail stays: Find jobs is useful before the first application
        WelcomeImport.Visibility = File.Exists(LegacyImport.DefaultPath) ? Visibility.Visible : Visibility.Collapsed;
        var q = Search.Text.Trim();
        var apps = _s.Apps.Where(a => q.Length == 0
            || a.Company.Contains(q, StringComparison.CurrentCultureIgnoreCase)
            || a.Role.Contains(q, StringComparison.CurrentCultureIgnoreCase)
            || a.Skills.Any(k => k.Contains(q, StringComparison.CurrentCultureIgnoreCase))).ToList();

        RenderToday(apps);
        Columns.ItemsSource = BoardStages.Select(st => new ColumnVm(st, apps.Where(a => Group(a.Stage) == st)
            .OrderBy(a => _s.Next(a)?.Due ?? DateOnly.MaxValue).Select(Card).ToList())).ToList();
        Rows.ItemsSource = apps.OrderBy(a => Order(a.Stage)).ThenByDescending(a => a.AppliedOn ?? a.Created).Select(Card).ToList();
        RenderInsights();
        RenderDiscover();
        OnView(this, new RoutedEventArgs()); // last: the Today title is the greeting set above
    }

    private void RenderToday(List<JobApplication> apps)
    {
        var today = _s.Today;
        var hour = DateTime.Now.Hour;
        Greeting.Text = hour < 12 ? T("Good morning", "Günaydın") : hour < 18 ? T("Good afternoon", "İyi günler") : T("Good evening", "İyi akşamlar");

        var items = apps.Select(a => (a, step: _s.Next(a))).Where(x => x.step is not null)
                        .Select(x => new AgendaItem(x.a, x.step!, today)).OrderBy(i => i.Step.Due).ToList();
        var weekEnd = today.AddDays(7);
        var groups = new List<AgendaGroup>
        {
            new(T("Overdue", "Gecikmiş"), items.Where(s => s.Step.Due < today).ToList()),
            new(T("Today", "Bugün"), items.Where(s => s.Step.Due == today).ToList()),
            new(T("Coming up", "Yaklaşan"), items.Where(s => s.Step.Due > today && s.Step.Due <= weekEnd).ToList()),
        }.Where(g => g.Items.Count > 0).ToList();
        Agenda.ItemsSource = groups;
        AllClear.Visibility = groups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        var dueNow = items.Count(s => s.Step.Due <= today);
        var interviews = apps.Count(a => a.Stage == Stage.Interview && a.InterviewOn >= today && a.InterviewOn <= weekEnd);
        TodaySummary.Text = (dueNow, interviews) switch
        {
            (0, 0) => T("A quiet day. Good time to find one great posting.", "Sakin bir gün. Güzel bir ilan bulmak için iyi zaman."),
            _ => T($"{Plural(dueNow, "thing needs", "things need")} you today · {Plural(interviews, "interview", "interviews")} this week",
                   $"Bugün {dueNow} iş seni bekliyor · bu hafta {interviews} görüşme"),
        };

        var goal = Math.Max(1, _s.Current.Settings.WeeklyGoal);
        var weekly = Insights.Weekly(apps, today);
        var done = weekly[^1];
        WeekLabel.Text = T("Applications this week", "Bu haftaki başvurular");
        WeekDone.Text = done.ToString(CultureInfo.CurrentCulture);
        WeekGoal.Text = T($"of {goal}", $"/ {goal} hedef");
        WeekBar.Value = Math.Min(1.0, done / (double)goal);
        WeekNote.Text = done >= goal ? T("Goal reached. From here, only the postings that really fit.", "Hedef tamam. Bundan sonra yalnız gerçekten uyan ilanlar.")
                                     : T($"{goal - done} to go — each one tailored beats ten rushed.", $"{goal - done} tane kaldı — özenli bir başvuru, aceleyle yapılmış ondan iyidir.");
        var max = Math.Max(goal, weekly.Max());
        WeekBars.ItemsSource = weekly.Select((c, i) => new
        {
            Height = Math.Max(2.0, 52.0 * c / max),
            Fill = i == weekly.Length - 1 ? Res("Accent", "#005FB8") : Res("ControlStrongFillColorDefaultBrush", "#8A8A8A"),
            Tip = (i == weekly.Length - 1 ? T("This week", "Bu hafta") : T($"{weekly.Length - 1 - i} weeks ago", $"{weekly.Length - 1 - i} hafta önce")) + $": {c}",
        }).ToList();

        var f = Insights.FunnelOf(apps);
        RateLabel.Text = T("Reply rate", "Yanıt oranı");
        RateValue.Text = f.Applied == 0 ? "—" : $"%{Math.Round(100.0 * f.Responded / f.Applied)}";
        RateNote.Text = T($"{f.Responded} of {f.Applied} sent", $"{f.Applied} başvurudan {f.Responded}");
        var replies = Insights.ReplyDays(apps);
        WaitLabel.Text = T("Typical reply", "Tipik yanıt süresi");
        var med = Insights.Median(replies);
        WaitValue.Text = med is { } m ? T($"{m} days", $"{m} gün") : "—";
        WaitNote.Text = replies.Count >= Insights.MinSamples
            ? T($"Follow-ups tuned to you: day {_s.ColdGap}", $"Takipler sana göre: {_s.ColdGap}. gün")
            : T($"Learning from your replies ({replies.Count}/{Insights.MinSamples})", $"Yanıtlarından öğreniyor ({replies.Count}/{Insights.MinSamples})");
    }

    private static string Plural(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";

    private void RenderInsights()
    {
        var apps = _s.Apps;
        Findings.ItemsSource = Insights.Findings(apps, Turkish);

        var f = Insights.FunnelOf(apps);
        FunnelBars.Items.Clear();
        foreach (var (label, value, brush) in new[]
                 {
                     (T("Tracked", "Takip edilen"), f.Saved, StageBrush(Stage.Saved)), (T("Sent", "Gönderilen"), f.Applied, StageBrush(Stage.Applied)),
                     (T("Got a reply", "Yanıt alan"), f.Responded, StageBrush(Stage.Applied)), (T("Interview", "Görüşme"), f.Interview, StageBrush(Stage.Interview)),
                     (T("Offer", "Teklif"), f.Offer, StageBrush(Stage.Offer)),
                 })
            FunnelBars.Items.Add(Bar(label, value.ToString(CultureInfo.CurrentCulture), f.Saved == 0 ? 0 : value / (double)f.Saved, brush));

        SourceBars.Items.Clear();
        var rates = Insights.RatesBy(apps, a => a.Source.ToString());
        if (rates.Count == 0) SourceBars.Items.Add(new TextBlock { Text = T("No sent applications yet.", "Henüz gönderilmiş başvuru yok."), Foreground = Secondary, FontSize = 12 });
        foreach (var r in rates)
            SourceBars.Items.Add(Bar(Insights.SourceName(r.Key, Turkish), $"%{r.ResponseRate * 100:0}  ·  {r.Responded}/{r.Sent}", r.ResponseRate, Res("Accent", "#005FB8")));

        var offers = apps.Where(a => a.Stage == Stage.Offer).ToList();
        OffersEmpty.Text = T("When you get offers, they appear here side by side — salary, mode, location and fit.", "Teklif aldığında burada yan yana görünür: maaş, çalışma şekli, konum ve uyum.");
        OffersEmpty.Visibility = offers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Offers.Items.Clear();
        foreach (var o in offers)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
            sp.Children.Add(new TextBlock { Text = o.Company, FontSize = 16, FontWeight = FontWeights.SemiBold });
            sp.Children.Add(new TextBlock { Text = o.Role, FontSize = 12, Foreground = Secondary, Margin = new Thickness(0, 0, 0, 10) });
            foreach (var (k, v) in new[] { (T("Salary", "Maaş"), o.Salary.Length > 0 ? o.Salary : "—"), (T("Mode", "Çalışma"), ModeText(o.WorkMode)),
                                           (T("Location", "Konum"), o.Location.Length > 0 ? o.Location : "—"), (T("Fit", "Uyum"), o.Fit is { } ft ? $"%{ft}" : "—") })
            {
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                row.Children.Add(new TextBlock { Text = k, Width = 80, FontSize = 13, Foreground = Secondary });
                row.Children.Add(new TextBlock { Text = v, FontSize = 13 });
                sp.Children.Add(row);
            }
            Offers.Items.Add(sp);
        }
    }

    private static Grid Bar(string label, string value, double ratio, Brush fill)
    {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var head = new DockPanel();
        var v = new TextBlock { Text = value, FontSize = 12, Foreground = Secondary };
        DockPanel.SetDock(v, Dock.Right);
        head.Children.Add(v);
        head.Children.Add(new TextBlock { Text = label, FontSize = 13 });
        g.Children.Add(head);
        var track = new Grid { Height = 6, Margin = new Thickness(0, 5, 0, 0) };
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, ratio), GridUnitType.Star) });
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, 1 - ratio), GridUnitType.Star) });
        var bg = new Border { CornerRadius = new CornerRadius(3) };
        bg.SetResourceReference(Border.BackgroundProperty, "SubtleFillColorSecondaryBrush");
        Grid.SetColumnSpan(bg, 2);
        track.Children.Add(bg);
        track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = fill });
        Grid.SetRow(track, 1);
        g.Children.Add(track);
        return g;
    }

    // ───────────── Board / list helpers ─────────────

    private static readonly Stage[] BoardStages = [Stage.Saved, Stage.Applied, Stage.Interview, Stage.Offer, Stage.Rejected];
    private static Stage Group(Stage s) => s is Stage.Silent or Stage.Withdrawn ? Stage.Rejected : s;
    private static int Order(Stage s) => Array.IndexOf(BoardStages, Group(s));
    private CardVm Card(JobApplication a) => new(a, _s.Next(a), _s.Today);

    // ───────────── Events ─────────────

    private void OnView(object sender, RoutedEventArgs e)
    {
        if (TodayView is null || _s is null) return;
        var empty = _s.Apps.Count == 0;
        var today = TodayTab.IsChecked == true;
        WelcomeView.Visibility = empty && today ? Visibility.Visible : Visibility.Collapsed;
        TodayView.Visibility = !empty && today ? Visibility.Visible : Visibility.Collapsed;
        BoardView.Visibility = BoardTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ListPane.Visibility = ListTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        InsightsView.Visibility = InsightsTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        DiscoverView.Visibility = DiscoverTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        FindView.Visibility = FindTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SearchHost.Visibility = FindTab.IsChecked == true || DiscoverTab.IsChecked == true ? Visibility.Hidden : Visibility.Visible;

        // One serif title per page, and a line on what the page is for.
        (PageTitle.Text, PageSub.Text) =
            today ? (empty ? "" : Greeting.Text, empty ? "" : TodaySummary.Text)
            : BoardTab.IsChecked == true ? (T("Board", "Pano"), T("Every application by stage. Drag a card to move it.", "Her başvuru aşamasıyla. Kartı sürükleyerek taşı."))
            : ListTab.IsChecked == true ? (T("List", "Liste"), T("All applications in one table.", "Tüm başvurular tek tabloda."))
            : InsightsTab.IsChecked == true ? (T("Insights", "İçgörüler"), T("What works in your search, from your own numbers.", "Kendi sayılarından, aramanda neyin işe yaradığı."))
            : FindTab.IsChecked == true ? (T("Find jobs", "İlan Bul"), FindSubtitle())
            : (T("Discover", "Keşfet"), T("Jobs other apps on this PC suggest.", "Bu bilgisayardaki diğer uygulamaların önerdiği ilanlar."));
        PageHead.Visibility = PageTitle.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Greeting.Visibility = Visibility.Collapsed; TodaySummary.Visibility = Visibility.Collapsed;
        UpdateHint();
    }

    private void OnKeys(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        RadioButton? tab = e.Key switch { Key.D1 => TodayTab, Key.D2 => BoardTab, Key.D3 => ListTab, Key.D4 => InsightsTab, Key.D5 => FindTab, Key.D6 when DiscoverTab.IsVisible => DiscoverTab, _ => null };
        if (e.Key == Key.K) { Search.Focus(); Search.SelectAll(); e.Handled = true; return; }
        if (tab is null) return;
        tab.IsChecked = true; tab.Focus(); e.Handled = true;
    }

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_s is not null) Render();
    }

    private void OnFind(object sender, ExecutedRoutedEventArgs e) { Search.Focus(); Search.SelectAll(); }

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        var w = new AddWindow(_s) { Owner = this };
        if (w.ShowDialog() == true && w.Result is { } a) Open(a);
    }

    private void OnSettings(object sender, RoutedEventArgs e)
    {
        SettingsNav.IsChecked = false; // a rail button, not a page
        new SettingsWindow(_s) { Owner = this }.ShowDialog();
    }

    private void OnDemo(object sender, RoutedEventArgs e) { _s.EnterDemo(); Render(); }
    private void OnExitDemo(object sender, RoutedEventArgs e) => _s.ExitDemo();

    private void OnImportLegacy(object sender, RoutedEventArgs e) => SettingsWindow.ImportLegacy(_s, this);

    private void Open(JobApplication a, int tab = 0) => new DetailWindow(_s, a, tab) { Owner = this }.ShowDialog();

    private void OnCardOpen(object sender, RoutedEventArgs e) { if (((FrameworkElement)sender).Tag is JobApplication a) Open(a); }

    private void OnAgendaOpen(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is AgendaItem i) Open(i.App, i.Step.Kind == NextKind.Prepare ? 2 : 0);
    }

    /// <summary>The row's main action: drafts a message, opens prep, or does the step.</summary>
    private void OnAgendaPrimary(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (((FrameworkElement)sender).Tag is not AgendaItem i) return;
        switch (i.Step.Kind)
        {
            case NextKind.FollowUp or NextKind.ThankYou or NextKind.RespondToOffer: Open(i.App, 3); break;
            case NextKind.Prepare: Open(i.App, 2); break;
            default: FollowUp.Complete(i.App, i.Step.Kind, _s.Today); _s.Save(); break;
        }
    }

    private void OnAgendaSnooze(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (((FrameworkElement)sender).Tag is not AgendaItem i) return;
        FollowUp.Snooze(i.App, _s.Today); _s.Save();
    }

    private void OnAgendaDone(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (((FrameworkElement)sender).Tag is not AgendaItem i) return;
        FollowUp.Complete(i.App, i.Step.Kind, _s.Today);
        if (i.Step.Kind == NextKind.Prepare || i.Step.Kind == NextKind.RespondToOffer) FollowUp.Snooze(i.App, _s.Today, 1);
        _s.Save();
    }

    // Context menu on board cards: move to any stage (keyboard-accessible alternative to drag and drop).
    private void OnCardMenu(object sender, RoutedEventArgs e)
    {
        var menu = (ContextMenu)sender;
        if (menu.Tag is not JobApplication a) return;
        menu.Items.Clear();
        foreach (var st in Enum.GetValues<Stage>())
        {
            var mi = new MenuItem { Header = StageText(st), IsChecked = a.Stage == st };
            mi.Click += (_, _) => { a.MoveTo(st, _s.Today); _s.Save(); };
            menu.Items.Add(mi);
        }
    }

    private Point _dragStart;
    private void OnCardDrag(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) { _dragStart = e.GetPosition(this); return; }
        var p = e.GetPosition(this);
        if (Math.Abs(p.X - _dragStart.X) < 8 && Math.Abs(p.Y - _dragStart.Y) < 8) return;
        if (((FrameworkElement)sender).Tag is JobApplication a)
            DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(typeof(JobApplication), a), DragDropEffects.Move);
    }

    private void OnColumnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(JobApplication)) is JobApplication a && ((FrameworkElement)sender).Tag is Stage st && Group(a.Stage) != st)
        {
            a.MoveTo(st, _s.Today); _s.Save();
        }
        e.Handled = true;
    }

    // Dropping an .eml file anywhere reads it locally and suggests a status change.
    private void OnFileDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(typeof(JobApplication))) return;
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnFileDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        foreach (var f in files.Where(f => f.EndsWith(".eml", StringComparison.OrdinalIgnoreCase)))
            new EmailWindow(_s, File.ReadAllText(f)) { Owner = this }.ShowDialog();
    }

    // ───────────── View models ─────────────

    public sealed record AgendaGroup(string Title, List<AgendaItem> Items)
    {
        public string Count => Items.Count.ToString(CultureInfo.CurrentCulture);
    }

    public sealed class AgendaItem
    {
        public AgendaItem(JobApplication a, NextStep s, DateOnly today)
        {
            App = a; Step = s;
            var late = s.Due < today;
            Accent = late ? Critical : s.Kind is NextKind.Prepare or NextKind.ThankYou or NextKind.RespondToOffer ? Caution : Res("Accent", "#005FB8");
            Tint = Ui.Tint(Accent, 40);
            WhenBrush = late ? Critical : Secondary;
            Glyph = Ui.Glyph(s.Kind);
            Action = StepText(s.Kind);
            Company = a.Role.Length > 0 ? $"{a.Company} · {a.Role}" : a.Company;
            When = (late ? "⚠ " : "") + Relative(s.Due, today);
            Detail = s.Kind switch
            {
                NextKind.FollowUp => T($"No reply for {s.DaysWaiting} days. A short, polite note is ready.", $"{s.DaysWaiting} gündür yanıt yok. Kısa ve nazik bir mesaj hazır."),
                NextKind.ThankYou => T("Interview done. A thank-you within 2 days leaves a mark.", "Görüşme bitti. 2 gün içinde teşekkür iz bırakır."),
                NextKind.Prepare => T($"Interview {Relative(a.InterviewOn!.Value, today)}. Questions from the posting are ready.", $"Görüşme {Relative(a.InterviewOn!.Value, today)}. İlandan çıkan sorular hazır."),
                NextKind.ApplyBeforeDeadline => T($"Deadline {Date(a.Deadline)}", $"Son gün {Date(a.Deadline)}") + (a.Fit is { } f ? T($" · {f}% fit", $" · %{f} uyum") : ""),
                NextKind.ConsiderSilent => T($"{s.DaysWaiting} days of silence. Closing it frees your head.", $"{s.DaysWaiting} gündür ses yok. Kapatmak aklını rahatlatır."),
                NextKind.PostingGone => T("The company took the posting down. Close it, or keep it if you still want to reach them.", "Şirket ilanı kaldırmış. Kapatabilir ya da yine de ulaşmak istersen tutabilirsin."),
                _ => T("Ask for a few days if you need them.", "Gerekirse birkaç gün süre iste."),
            };
            PrimaryText = s.Kind switch
            {
                NextKind.FollowUp or NextKind.ThankYou or NextKind.RespondToOffer => T("Write message", "Mesaj yaz"),
                NextKind.Prepare => T("Open prep", "Hazırlığı aç"),
                NextKind.ApplyBeforeDeadline => T("I applied", "Başvurdum"),
                _ => T("Close it", "Kapat"),
            };
            SnoozeText = T("Snooze 2 days", "2 gün ertele");
            DoneText = s.Kind switch
            {
                NextKind.FollowUp => T("Mark as followed up", "Takip edildi olarak işaretle"),
                NextKind.ThankYou => T("Mark thank-you as sent", "Teşekkür gönderildi"),
                _ => T("Done", "Tamam"),
            };
            Spoken = $"{Action}, {Company}, {When}. {Detail}";
        }

        public JobApplication App { get; }
        public NextStep Step { get; }
        public string Action { get; }
        public string Company { get; }
        public string Detail { get; }
        public string When { get; }
        public string Glyph { get; }
        public Brush Accent { get; }
        public Brush Tint { get; }
        public Brush WhenBrush { get; }
        public string PrimaryText { get; }
        public string SnoozeText { get; }
        public string DoneText { get; }
        public string Spoken { get; }
    }

    public sealed class ColumnVm(Stage stage, List<CardVm> items)
    {
        public Stage Stage { get; } = stage;
        public string Title { get; } = stage == Stage.Rejected ? T("Closed", "Kapandı") : StageText(stage);
        public Brush Brush { get; } = StageBrush(stage);
        public string Count { get; } = items.Count.ToString(CultureInfo.CurrentCulture);
        public List<CardVm> Items { get; } = items;
        public string Empty { get; } = T("Drag a card here", "Kartı buraya sürükle");
        public Visibility EmptyVisible { get; } = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // ───────────── Discover (suggestions from other apps on this PC) ─────────────

    private System.Windows.Threading.DispatcherTimer? _suggestTimer;

    /// <summary>Picks up inbox files and provider updates while Rota is open (debounced: apps write a few files at once).</summary>
    private void WatchSuggestions()
    {
        try
        {
            Directory.CreateDirectory(State.DataFolder);
            var w = new FileSystemWatcher(State.DataFolder, "*.json") { IncludeSubdirectories = true, EnableRaisingEvents = true };
            _suggestTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _suggestTimer.Tick += (_, _) => { _suggestTimer.Stop(); _s.LoadSuggestions(); };
            void Kick(object _, FileSystemEventArgs e)
            {
                if (!e.FullPath.Contains(Path.DirectorySeparatorChar + "inbox") && !e.FullPath.Contains(Path.DirectorySeparatorChar + "providers")) return;
                if (e.Name?.EndsWith("decisions.json") == true) return; // our own writes
                Dispatcher.BeginInvoke(() => { _suggestTimer.Stop(); _suggestTimer.Start(); });
            }
            w.Created += Kick; w.Changed += Kick; w.Renamed += (o, e) => Kick(o, e);
            Closed += (_, _) => w.Dispose();
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { }
    }

    private void RenderDiscover()
    {
        var providers = _s.IsDemo ? [] : _s.Providers;
        DiscoverTab.Visibility = providers.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var open = _s.OpenSuggestions;
        DiscoverTab.Content = open > 0 ? $"{T("Discover", "Keşfet")} ({open})" : T("Discover", "Keşfet");
        if (providers.Count == 0 && DiscoverTab.IsChecked == true) TodayTab.IsChecked = true;
        ProviderList.ItemsSource = providers.Select(p => new ProviderVm(p, p.Open(_s.Data.Applications).OrderByDescending(x => x.Fit ?? 0).ThenByDescending(x => x.Score ?? 0).Select(x => new SuggestionVm(p, x)).ToList())).ToList();
    }

    private void OnSuggestionSave(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        var vm = (SuggestionVm)((FrameworkElement)sender).Tag;
        _s.Accept(vm.P, vm.S);
    }

    private void OnSuggestionDismiss(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        var vm = (SuggestionVm)((FrameworkElement)sender).Tag;
        _s.Dismiss(vm.P, vm.S);
    }

    private void OnSuggestionLink(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        var vm = (SuggestionVm)((FrameworkElement)sender).Tag;
        if (Uri.TryCreate(vm.S.Url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https")
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(u.ToString()) { UseShellExecute = true });
    }

    private void OnProviderOpen(object sender, RoutedEventArgs e) => StartProvider(((ProviderVm)((FrameworkElement)sender).Tag).P, "");

    private void OnProviderScan(object sender, RoutedEventArgs e)
    {
        var vm = (ProviderVm)((FrameworkElement)sender).Tag;
        if (StartProvider(vm.P, vm.P.ScanArgs)) ((Button)sender).IsEnabled = false; // the list refreshes itself when results arrive
    }

    private bool StartProvider(Provider p, string args)
    {
        if (p.Launch.Length == 0 || !File.Exists(p.Launch)) return false;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(p.Launch, args) { UseShellExecute = true });
        return true;
    }

    public sealed class ProviderVm(Provider p, List<SuggestionVm> items)
    {
        public Provider P { get; } = p;
        public List<SuggestionVm> Items { get; } = items;
        public string Title => P.Name;
        public string Subtitle => (P.Updated is { } u ? T($"Updated {u:g}", $"Güncellendi: {u:d MMM HH:mm}") : "") + $" · {Items.Count} " + T("suggestions", "öneri");
        public string ScanText => T("Search now", "Şimdi tara");
        public string OpenText => T("Open", "Aç");
        public Visibility ScanVisible => P.ScanArgs.Length > 0 && File.Exists(P.Launch) ? Visibility.Visible : Visibility.Collapsed;
        public Visibility OpenVisible => File.Exists(P.Launch) ? Visibility.Visible : Visibility.Collapsed;
        public string EmptyText => T("Nothing new right now.", "Şu an yeni öneri yok.");
        public Visibility EmptyVisible => Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public sealed class SuggestionVm(Provider p, Suggestion s)
    {
        public Provider P { get; } = p;
        public Suggestion S { get; } = s;
        public string Line => string.Join("  ·  ", new[] { S.Company, S.Remote ? T("Remote", "Uzaktan") : S.Location, S.Source }.Where(x => !string.IsNullOrWhiteSpace(x)));
        public string FitText => T($"CV fit {S.Fit}%", $"CV uyumu %{S.Fit}");
        public Visibility FitVisible => S.Fit is > 0 ? Visibility.Visible : Visibility.Collapsed;
        public string ScoreText => T($"Match {S.Score}", $"Uygunluk {S.Score}");
        public Visibility ScoreVisible => S.Score is > 0 ? Visibility.Visible : Visibility.Collapsed;
        public Visibility NoteVisible => S.Note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        public string SaveText => T("Save", "Kaydet");
        public string LinkTip => T("Open the posting", "İlanı aç");
        public string DismissTip => T("Not interested", "İlgilenmiyorum");
    }

    public sealed class CardVm
    {
        public CardVm(JobApplication a, NextStep? s, DateOnly today)
        {
            App = a;
            Company = a.Company.Length > 0 ? a.Company : T("(no company)", "(şirket yok)");
            Role = string.Join(" · ", new[] { a.Role, a.Location }.Where(x => x.Length > 0));
            SourceText = Ui.SourceText(a.Source);
            StageText = Ui.StageText(a.Stage);
            StageBrush = Ui.StageBrush(a.Stage);
            AppliedText = a.AppliedOn?.ToString("d MMM", CultureInfo.CurrentCulture) ?? "—";
            FitVisible = a.Fit is null ? Visibility.Collapsed : Visibility.Visible;
            FitText = a.Fit is { } f ? T($"{f}% fit", $"%{f} uyum") : "";
            FitShort = a.Fit is { } g ? $"%{g}" : "—";
            FitBrush = a.Fit switch { >= 75 => Success, < 50 => Critical, _ => Secondary };
            NextVisible = s is null ? Visibility.Collapsed : Visibility.Visible;
            var late = s is not null && s.Due < today;
            NextGlyph = s is null ? "" : late ? "" : Glyph(s.Kind);
            NextText = s is null ? (JobApplication.IsOpen(a.Stage) ? "—" : Ui.StageText(a.Stage)) : $"{StepText(s.Kind)} · {Relative(s.Due, today)}";
            NextBrush = late ? Critical : Secondary;
            Spoken = $"{Company}, {a.Role}, {StageText}" + (s is null ? "" : $", {NextText}");
        }

        public JobApplication App { get; }
        public string Company { get; }
        public string Role { get; }
        public string SourceText { get; }
        public string StageText { get; }
        public Brush StageBrush { get; }
        public string AppliedText { get; }
        public Visibility FitVisible { get; }
        public string FitText { get; }
        public string FitShort { get; }
        public Brush FitBrush { get; }
        public Visibility NextVisible { get; }
        public string NextGlyph { get; }
        public string NextText { get; }
        public Brush NextBrush { get; }
        public string Spoken { get; }
    }
}
