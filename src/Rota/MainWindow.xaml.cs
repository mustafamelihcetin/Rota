using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Rota.Core;

namespace Rota;

public partial class MainWindow : Window
{
    private static readonly bool Turkish = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr";
    private static string T(string en, string tr) => Turkish ? tr : en;

    private readonly DateOnly _today = DateOnly.FromDateTime(DateTime.Today);
    private readonly List<JobApplication> _apps;

    public MainWindow()
    {
        InitializeComponent();
        // 0.1 is a design shell: it shows made-up sample data. Real storage arrives in 0.2.
        _apps = SampleData.Create(_today);
        ApplyTexts();
        Render();

        // Opens a given view directly (used for screenshots): Rota.exe --view board|list
        var args = Environment.GetCommandLineArgs();
        var i = Array.IndexOf(args, "--view");
        if (i > 0 && i + 1 < args.Length)
        {
            if (args[i + 1] == "board") BoardTab.IsChecked = true;
            else if (args[i + 1] == "list") ListTab.IsChecked = true;
        }
    }

    private void ApplyTexts()
    {
        TodayTab.Content = T("Today", "Bugün");
        BoardTab.Content = T("Board", "Pano");
        ListTab.Content = T("List", "Liste");
        SearchHint.Text = T("Search", "Ara");
        AddLabel.Text = T("Add", "Ekle");
        AddButton.ToolTip = T("Paste a job link or text (coming in 0.2)", "İlan bağlantısı ya da metni yapıştır (0.2'de)");
        HRole.Text = T("Company / role", "Şirket / pozisyon");
        HStage.Text = T("Stage", "Aşama");
        HSource.Text = T("Source", "Kaynak");
        HApplied.Text = T("Applied", "Başvuru");
        HFit.Text = T("Fit", "Uyum");
        HNext.Text = T("Next step", "Sonraki adım");
    }

    private void Render()
    {
        var q = Search.Text.Trim();
        var apps = _apps.Where(a => q.Length == 0
            || a.Company.Contains(q, StringComparison.CurrentCultureIgnoreCase)
            || a.Role.Contains(q, StringComparison.CurrentCultureIgnoreCase)).ToList();
        RenderToday(apps);
        Columns.ItemsSource = BoardStages.Select(s => new ColumnVm(s, apps.Where(a => Group(a.Stage) == s).Select(Card).ToList())).ToList();
        Rows.ItemsSource = apps.OrderBy(a => Order(a.Stage)).ThenByDescending(a => a.AppliedOn).Select(Card).ToList();
    }

    // ───────────── Today ─────────────

    private void RenderToday(List<JobApplication> apps)
    {
        var hour = DateTime.Now.Hour;
        Greeting.Text = hour < 12 ? T("Good morning", "Günaydın") : hour < 18 ? T("Good afternoon", "İyi günler") : T("Good evening", "İyi akşamlar");

        var steps = apps.Select(a => (App: a, Step: FollowUp.Next(a, _today))).Where(x => x.Step is not null)
                        .Select(x => new AgendaItemVm(x.App, x.Step!, _today)).OrderBy(i => i.Due).ToList();
        var weekEnd = _today.AddDays(7);
        var groups = new List<AgendaGroupVm>
        {
            new(T("Overdue", "Gecikmiş"), steps.Where(s => s.Due < _today).ToList()),
            new(T("Today", "Bugün"), steps.Where(s => s.Due == _today).ToList()),
            new(T("This week", "Bu hafta"), steps.Where(s => s.Due > _today && s.Due <= weekEnd).ToList()),
        };
        Agenda.ItemsSource = groups.Where(g => g.Items.Count > 0).ToList();

        var dueNow = steps.Count(s => s.Due <= _today);
        var interviews = apps.Count(a => a.Stage == Stage.Interview && a.InterviewOn >= _today && a.InterviewOn <= weekEnd);
        TodaySummary.Text = T($"{dueNow} things need you today · {interviews} interviews this week",
                              $"Bugün {dueNow} iş seni bekliyor · bu hafta {interviews} görüşme");

        // Weekly rhythm (goal from settings later; 5 is the planned default).
        const int goal = 5;
        var monday = _today.AddDays(-(((int)_today.DayOfWeek + 6) % 7));
        var done = apps.Count(a => a.AppliedOn >= monday);
        WeekLabel.Text = T("This week", "Bu hafta");
        WeekDone.Text = done.ToString(CultureInfo.CurrentCulture);
        WeekGoal.Text = T($"/ {goal} applications", $"/ {goal} başvuru");
        WeekBar.Value = Math.Min(1.0, done / (double)goal);
        WeekNote.Text = done >= goal ? T("Goal reached — quality over quantity from here.", "Hedef tamam — bundan sonrası nitelik.")
                                     : T($"{goal - done} more, each one tailored.", $"{goal - done} tane daha, her biri özenle.");

        var sent = apps.Where(a => a.Stage != Stage.Saved).ToList();
        var answered = sent.Count(a => a.Stage is Stage.Interview or Stage.Offer or Stage.Rejected);
        RateLabel.Text = T("Response rate", "Yanıt oranı");
        RateValue.Text = sent.Count == 0 ? "—" : $"%{Math.Round(100.0 * answered / sent.Count)}";
        RateNote.Text = T($"{answered} of {sent.Count} applications", $"{sent.Count} başvurudan {answered}");
        WaitLabel.Text = T("Typical reply", "Ortalama yanıt");
        WaitValue.Text = T("7 days", "7 gün");
        WaitNote.Text = T("median, last 90 days", "ortanca, son 90 gün");
    }

    // ───────────── Board / List ─────────────

    private static readonly Stage[] BoardStages = [Stage.Saved, Stage.Applied, Stage.Interview, Stage.Offer, Stage.Rejected];
    private static Stage Group(Stage s) => s is Stage.Silent or Stage.Withdrawn ? Stage.Rejected : s;
    private static int Order(Stage s) => Array.IndexOf(BoardStages, Group(s));

    private CardVm Card(JobApplication a) => new(a, FollowUp.Next(a, _today), _today);

    private void OnView(object sender, RoutedEventArgs e)
    {
        if (TodayView is null) return;
        TodayView.Visibility = TodayTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        BoardView.Visibility = BoardTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ListPane.Visibility = ListTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSearch(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_apps is not null) Render();
    }

    private void OnAdd(object sender, RoutedEventArgs e) => Search.Focus();

    // ───────────── Shared presentation ─────────────

    // Theme brush for plain captions; bound brushes must never be null or the text disappears.
    internal static Brush Muted => (Brush)Application.Current.FindResource("TextFillColorSecondaryBrush");

    internal static Brush Hex(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFrom(hex)!; b.Freeze(); return b; }
    internal static Brush Tint(string hex) { var c = (Color)ColorConverter.ConvertFromString(hex); var b = new SolidColorBrush(Color.FromArgb(38, c.R, c.G, c.B)); b.Freeze(); return b; }

    internal static string StageColor(Stage s) => s switch
    {
        Stage.Saved => "#8C8C99", Stage.Applied => "#5B9BFF", Stage.Interview => "#FFB85C",
        Stage.Offer => "#3FBF8A", Stage.Rejected => "#E5605A", _ => "#7A7A86",
    };

    internal static string StageText(Stage s) => s switch
    {
        Stage.Saved => T("Saved", "Kaydedildi"), Stage.Applied => T("Applied", "Başvuruldu"), Stage.Interview => T("Interview", "Görüşme"),
        Stage.Offer => T("Offer", "Teklif"), Stage.Rejected => T("Closed", "Kapandı"), Stage.Withdrawn => T("Withdrawn", "Vazgeçildi"),
        _ => T("Silent", "Sessiz"),
    };

    internal static string SourceText(Source s) => s switch
    {
        Source.LinkedIn => "LinkedIn", Source.KariyerNet => "Kariyer.net", Source.Referral => T("Referral", "Referans"),
        Source.CompanySite => T("Company site", "Şirket sitesi"), _ => T("Other", "Diğer"),
    };

    internal static string StepText(NextKind k) => k switch
    {
        NextKind.ApplyBeforeDeadline => T("Apply", "Başvur"),
        NextKind.FollowUp => T("Follow up", "Takip et"),
        NextKind.ThankYou => T("Send a thank-you", "Teşekkür yaz"),
        NextKind.ConsiderSilent => T("Move to Silent?", "Sessiz'e taşı?"),
        NextKind.Prepare => T("Prepare", "Hazırlan"),
        _ => T("Reply to offer", "Teklife yanıt ver"),
    };

    internal static string Relative(DateOnly d, DateOnly today)
    {
        var n = d.DayNumber - today.DayNumber;
        return n switch
        {
            0 => T("today", "bugün"), 1 => T("tomorrow", "yarın"), -1 => T("yesterday", "dün"),
            < 0 => T($"{-n} days late", $"{-n} gün gecikti"),
            _ => T($"in {n} days", $"{n} gün sonra"),
        };
    }

    public sealed record AgendaGroupVm(string Title, List<AgendaItemVm> Items);

    public sealed class AgendaItemVm
    {
        public AgendaItemVm(JobApplication a, NextStep s, DateOnly today)
        {
            Due = s.Due;
            Company = $"{a.Company} — {a.Role}";
            Action = StepText(s.Kind);
            var color = s.Due < today ? "#E5605A" : s.Kind is NextKind.Prepare or NextKind.ThankYou ? "#FFB85C" : StageColor(a.Stage);
            Brush = Hex(color); TintBrush = Tint(color);
            WhenBrush = s.Due < today ? Hex("#E5605A") : Muted;
            When = Relative(s.Due, today);
            Glyph = s.Kind switch
            {
                NextKind.FollowUp => "", NextKind.ThankYou => "", NextKind.Prepare => "",
                NextKind.ApplyBeforeDeadline => "", NextKind.ConsiderSilent => "", _ => "",
            };
            Detail = s.Kind switch
            {
                NextKind.FollowUp => T($"No reply for {s.DaysWaiting} days · a short, polite note works best",
                                       $"{s.DaysWaiting} gündür yanıt yok · kısa ve nazik bir not en iyisi"),
                NextKind.ThankYou => T("Interview done · a thank-you within 2 days", "Görüşme bitti · 2 gün içinde teşekkür"),
                NextKind.Prepare => T($"Interview {Relative(a.InterviewOn!.Value, today)} · review the posting and your notes",
                                      $"Görüşme {Relative(a.InterviewOn!.Value, today)} · ilanı ve notlarını gözden geçir"),
                NextKind.ApplyBeforeDeadline => T($"Deadline {a.Deadline:d MMM} · fit {a.Fit}%", $"Son gün {a.Deadline:d MMM} · uyum %{a.Fit}"),
                NextKind.ConsiderSilent => T($"{s.DaysWaiting} days of silence · close it and free your head",
                                             $"{s.DaysWaiting} gündür ses yok · kapat, aklın rahatlasın"),
                _ => T("Take your time, but answer within 3 days", "Acele etme ama 3 gün içinde yanıtla"),
            };
            SnoozeText = T("Snooze", "Ertele");
            DoneText = T("Done", "Tamam");
        }

        public DateOnly Due { get; }
        public string Company { get; }
        public string Action { get; }
        public string Detail { get; }
        public string When { get; }
        public string Glyph { get; }
        public Brush Brush { get; }
        public Brush TintBrush { get; }
        public Brush WhenBrush { get; }
        public string SnoozeText { get; }
        public string DoneText { get; }
    }

    public sealed class ColumnVm(Stage stage, List<CardVm> items)
    {
        public string Title { get; } = StageText(stage);
        public Brush Brush { get; } = Hex(StageColor(stage));
        public string Count { get; } = items.Count.ToString(CultureInfo.CurrentCulture);
        public List<CardVm> Items { get; } = items;
    }

    public sealed class CardVm
    {
        public CardVm(JobApplication a, NextStep? s, DateOnly today)
        {
            Company = a.Company;
            Role = string.IsNullOrEmpty(a.Location) ? a.Role : $"{a.Role} · {a.Location}";
            SourceText = MainWindow.SourceText(a.Source);
            StageText = MainWindow.StageText(a.Stage);
            StageBrush = Hex(StageColor(a.Stage));
            AppliedText = a.AppliedOn?.ToString("d MMM", CultureInfo.CurrentCulture) ?? "—";
            FitVisible = a.Fit is null ? Visibility.Collapsed : Visibility.Visible;
            FitText = a.Fit is { } f ? T($"{f}% fit", $"%{f} uyum") : "";
            FitShort = a.Fit is { } g ? $"%{g}" : "—";
            FitBrush = a.Fit switch { >= 75 => Hex("#3FBF8A"), >= 55 or null => Muted, _ => Hex("#E5605A") };
            NextVisible = s is null ? Visibility.Collapsed : Visibility.Visible;
            NextText = s is null ? (JobApplication.IsOpen(a.Stage) ? "—" : MainWindow.StageText(a.Stage)) : $"{StepText(s.Kind)} · {Relative(s.Due, today)}";
            NextBrush = s is not null && s.Due < today ? Hex("#E5605A") : Muted;
        }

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
        public string NextText { get; }
        public Brush NextBrush { get; }
    }
}
