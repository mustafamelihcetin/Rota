using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Rota.Core;
using static Rota.Ui;

namespace Rota;

/// <summary>Smart add: paste a link or the posting text, check the filled-in fields, save.</summary>
public partial class AddWindow : Window
{
    private readonly State _s;
    private ParsedPosting? _parsed;
    public JobApplication? Result { get; private set; }

    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        // A plain browser-like agent; no personal or identifying data is sent.
        h.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) Rota/0.2");
        h.DefaultRequestHeaders.AcceptLanguage.ParseAdd(Turkish ? "tr-TR,tr;q=0.9,en;q=0.8" : "en-US,en;q=0.9");
        return h;
    }

    internal AddWindow(State s)
    {
        _s = s;
        InitializeComponent();
        Title = Heading.Text = T("Add application", "Başvuru ekle");
        PasteLabel.Text = T("Paste the job link or the posting text", "İlan bağlantısını ya da ilan metnini yapıştır");
        PasteHelp.Text = T("Rota reads the company, role, location, deadline and skills. Links are fetched only when you press Read.",
                           "Rota şirketi, pozisyonu, konumu, son tarihi ve becerileri okur. Bağlantı yalnız Oku'ya bastığında açılır.");
        ReadButton.Content = T("Read", "Oku");
        DetailsLabel.Text = T("Details", "Ayrıntılar");
        LCompany.Content = T("_Company", "Ş_irket"); LRole.Content = T("_Role", "_Pozisyon"); LLocation.Content = T("_Location", "_Konum");
        LMode.Content = T("_Work mode", "Ç_alışma şekli"); LSource.Content = T("_Source", "_Kaynak"); LDeadline.Content = T("_Deadline", "Son _tarih");
        LUrl.Content = T("Posting _link", "İlan _bağlantısı");
        AppliedToday.Content = T("I already applied today", "Bugün başvurdum");
        SaveButton.Content = T("Save", "Kaydet");
        SaveButton.ToolTip = "Ctrl+S";
        CancelButton.Content = T("Cancel", "Vazgeç");
        SkillsLabel.Text = T("Skills in the posting", "İlandaki beceriler");

        foreach (var m in Enum.GetValues<WorkMode>()) Mode.Items.Add(new ComboBoxItem { Content = ModeText(m), Tag = m });
        foreach (var src in Enum.GetValues<Source>()) SourceBox.Items.Add(new ComboBoxItem { Content = SourceText(src), Tag = src });
        Mode.SelectedIndex = 0; SourceBox.SelectedIndex = 0;

        Paste.KeyDown += (_, e) => { if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && !Paste.Text.Contains('\n')) { e.Handled = true; OnRead(this, e); } };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; OnSave(this, e); } };
        Loaded += (_, _) =>
        {
            if (Clipboard.ContainsText() && Clipboard.GetText().Trim() is var c && c.StartsWith("http") && !c.Contains('\n')) { Paste.Text = c; Paste.SelectAll(); }
            Paste.Focus();
        };
    }

    private async void OnRead(object sender, RoutedEventArgs e)
    {
        var input = Paste.Text.Trim();
        if (input.Length == 0) { Paste.Focus(); return; }
        ReadButton.IsEnabled = false; Busy.Visibility = Visibility.Visible; ReadStatus.Text = "";
        try
        {
            if (Uri.TryCreate(input, UriKind.Absolute, out var u) && u.Scheme.StartsWith("http") && !input.Contains(' '))
            {
                try
                {
                    var html = await Http.GetStringAsync(u);
                    _parsed = PostingParser.FromHtml(html, input);
                    ReadStatus.Text = _parsed.Role.Length > 0 ? T("Read from the page. Check the fields below.", "Sayfadan okundu. Aşağıdaki alanları kontrol et.")
                                                              : T("The page didn't share details (it may need a login). Paste the posting text instead.", "Sayfa ayrıntı vermedi (giriş gerektiriyor olabilir). Bunun yerine ilan metnini yapıştır.");
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    _parsed = new ParsedPosting { Url = input, Source = PostingParser.SourceFromUrl(input) };
                    ReadStatus.Text = T("Couldn't open the link. Paste the posting text, or fill in the fields.", "Bağlantı açılamadı. İlan metnini yapıştır ya da alanları doldur.");
                }
            }
            else
            {
                _parsed = PostingParser.FromText(input);
                ReadStatus.Text = T("Read from the text. Check the fields below.", "Metinden okundu. Aşağıdaki alanları kontrol et.");
            }
            Fill(_parsed);
        }
        finally { ReadButton.IsEnabled = true; Busy.Visibility = Visibility.Collapsed; }
    }

    private void Fill(ParsedPosting p)
    {
        if (p.Company.Length > 0) Company.Text = p.Company;
        if (p.Role.Length > 0) Role.Text = p.Role;
        if (p.Location.Length > 0) Location.Text = p.Location;
        if (p.Url.Length > 0) Url.Text = p.Url;
        if (p.Deadline is { } d) Deadline.SelectedDate = d.ToDateTime(TimeOnly.MinValue);
        Select(Mode, p.WorkMode);
        Select(SourceBox, p.Source);

        SkillChips.Children.Clear();
        SkillsPanel.Visibility = p.Skills.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var fit = Skills.Fit(p.Skills, _s.CvText(""));
        foreach (var sk in p.Skills)
        {
            var has = fit is null || fit.Matched.Contains(sk);
            var chip = new Border { Child = new TextBlock { Text = (has ? "" : "✕ ") + sk, Foreground = has ? Primary : Critical } };
            chip.SetResourceReference(StyleProperty, "Chip");
            SkillChips.Children.Add(chip);
        }
        FitText.Text = fit is null ? (_s.Current.Cvs.Count == 0 ? T("Add a CV in Settings to see fit", "Uyumu görmek için Ayarlar'dan CV ekle") : "")
                                   : T($"{fit.Score}% fit", $"%{fit.Score} uyum");
        FitText.Foreground = fit?.Score switch { >= 75 => Success, < 50 => Critical, _ => Primary };
        MissingText.Text = fit is { Missing.Count: > 0 } ? T($"Not in your CV: {string.Join(", ", fit.Missing)}", $"CV'nde yok: {string.Join(", ", fit.Missing)}") : "";
    }

    private static void Select<T>(ComboBox box, T value)
    {
        foreach (ComboBoxItem i in box.Items) if (Equals(i.Tag, value)) { box.SelectedItem = i; return; }
    }

    private void OnCompanyChanged(object sender, TextChangedEventArgs e)
    {
        var d = Matching.Find(_s.Apps, Company.Text, Role.Text);
        DupBar.Visibility = d.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (d.Count == 0) return;
        var x = d[0];
        var when = x.Earlier.AppliedOn is { } ap ? Date(ap) : Date(x.Earlier.Created);
        DupText.Text = x.SameRole
            ? T($"You applied to {x.Earlier.Company} for a similar role ({x.Earlier.Role}) on {when} — it's {StageText(x.Earlier.Stage).ToLowerInvariant()}.",
                $"{x.Earlier.Company} şirketine {when} tarihinde benzer bir role ({x.Earlier.Role}) başvurmuştun — durumu: {StageText(x.Earlier.Stage).ToLowerInvariant()}.")
            : T($"You've applied to {x.Earlier.Company} before ({d.Count}×, last: {x.Earlier.Role}, {StageText(x.Earlier.Stage).ToLowerInvariant()}).",
                $"{x.Earlier.Company} şirketine daha önce başvurdun ({d.Count} kez, son: {x.Earlier.Role}, {StageText(x.Earlier.Stage).ToLowerInvariant()}).");
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (Company.Text.Trim().Length == 0 && Role.Text.Trim().Length == 0)
        {
            ReadStatus.Text = T("Add at least a company or a role.", "En az şirket ya da pozisyon gir.");
            ReadStatus.Foreground = Critical;
            Company.Focus();
            return;
        }
        var a = new JobApplication
        {
            Company = Company.Text.Trim(), Role = Role.Text.Trim(), Location = Location.Text.Trim(), Url = Url.Text.Trim(),
            WorkMode = (WorkMode)((ComboBoxItem)Mode.SelectedItem).Tag, Source = (Source)((ComboBoxItem)SourceBox.SelectedItem).Tag,
            Deadline = Deadline.SelectedDate is { } dd ? DateOnly.FromDateTime(dd) : null,
            Posting = _parsed?.Text ?? (Paste.Text.Contains('\n') ? Paste.Text.Trim() : ""),
            Skills = _parsed?.Skills ?? Skills.Find(Role.Text),
            CvVersion = _s.Current.Cvs.FirstOrDefault()?.Name ?? "",
            Stage = AppliedToday.IsChecked == true ? Stage.Applied : Stage.Saved,
        };
        if (a.Stage == Stage.Applied) a.AppliedOn = _s.Today;
        _s.Rescore(a);
        _s.Add(a);
        Result = a;
        DialogResult = true;
    }
}
