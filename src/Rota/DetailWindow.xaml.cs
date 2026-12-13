using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Rota.Core;
using static Rota.Ui;

namespace Rota;

/// <summary>One application: overview, posting and fit, interview prep, message drafts, files and history. Edits save on close.</summary>
public partial class DetailWindow : Window
{
    private readonly State _s;
    private readonly JobApplication _a;
    private bool _loading = true, _deleted;
    private bool _msgTr = Turkish;

    internal DetailWindow(State s, JobApplication a, int tab)
    {
        _s = s; _a = a;
        InitializeComponent();
        Texts();
        Load();
        Tabs.SelectedIndex = tab;
        _loading = false;
        Closing += (_, _) => { if (!_deleted) SaveFields(); };
        PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
    }

    private void Texts()
    {
        TOverview.Header = T("Overview", "Genel"); TPosting.Header = T("Posting & fit", "İlan ve uyum"); TPrep.Header = T("Interview prep", "Görüşme hazırlığı");
        TMessages.Header = T("Messages", "Mesajlar"); TFiles.Header = T("Files", "Dosyalar"); THistory.Header = T("History", "Geçmiş");
        LStage.Content = T("_Stage", "_Aşama");
        OpenLink.ToolTip = T("Open the posting", "İlanı aç"); System.Windows.Automation.AutomationProperties.SetName(OpenLink, (string)OpenLink.ToolTip);
        DeleteButton.ToolTip = T("Delete application", "Başvuruyu sil"); System.Windows.Automation.AutomationProperties.SetName(DeleteButton, (string)DeleteButton.ToolTip);
        LCompany.Content = T("_Company", "Ş_irket"); LRole.Content = T("_Role", "_Pozisyon"); LLocation.Content = T("_Location", "_Konum");
        LMode.Content = T("_Work mode", "Ç_alışma şekli"); LSource.Content = T("Sou_rce", "_Kaynak"); LSalary.Content = T("Sa_lary", "_Maaş");
        LApplied.Content = T("_Applied on", "_Başvuru tarihi"); LDeadline.Content = T("_Deadline", "Son _tarih"); LInterview.Content = T("_Interview on", "_Görüşme tarihi");
        LUrl.Content = T("Posting li_nk", "İlan bağlan_tısı"); LContact.Content = T("C_ontact", "_İletişim kişisi"); LNotes.Content = T("_Notes", "_Notlar");
        SavedHint.Text = T("Changes are saved automatically when you close this window.", "Değişiklikler pencereyi kapattığında kendiliğinden kaydedilir.");
        LCv.Content = T("C_V", "C_V"); PostingLabel.Text = T("Archived posting", "Arşivlenmiş ilan"); RescanButton.Content = T("Re-read skills", "Becerileri yeniden oku");
        MsgHelp.Text = T("Drafts filled in from this application. Copy, adjust, send from your own mail.", "Bu başvurudan doldurulmuş taslaklar. Kopyala, düzenle, kendi e-postandan gönder.");
        LangBox.Items.Add("Türkçe"); LangBox.Items.Add("English"); LangBox.SelectedIndex = _msgTr ? 0 : 1;
        FilesHelp.Text = T("Every application has its own folder for the CV you sent, cover letter and PDFs.", "Her başvurunun gönderdiğin CV, ön yazı ve PDF'ler için kendi klasörü var.");
        OpenFolder.Content = T("Open folder", "Klasörü aç"); AddFile.Content = T("Add files…", "Dosya ekle…"); ToPdf.Content = T("Word → PDF", "Word → PDF");
        foreach (var st in Enum.GetValues<Stage>()) StageBox.Items.Add(new ComboBoxItem { Content = StageText(st), Tag = st });
        foreach (var m in Enum.GetValues<WorkMode>()) Mode.Items.Add(new ComboBoxItem { Content = ModeText(m), Tag = m });
        foreach (var src in Enum.GetValues<Source>()) SourceBox.Items.Add(new ComboBoxItem { Content = SourceText(src), Tag = src });
        if (_s.IsDemo) { AddFile.IsEnabled = ToPdf.IsEnabled = OpenFolder.IsEnabled = false; FilesStatus.Text = T("Files are off in sample mode.", "Örnek modda dosyalar kapalı."); }
    }

    private static DateTime? Dt(DateOnly? d) => d?.ToDateTime(TimeOnly.MinValue);
    private static DateOnly? Do(DateTime? d) => d is { } x ? DateOnly.FromDateTime(x) : null;

    private void Load()
    {
        Title = _a.Company;
        Company.Text = _a.Company; Role.Text = _a.Role; Location.Text = _a.Location; Salary.Text = _a.Salary;
        Url.Text = _a.Url; Contact.Text = _a.Contact; Notes.Text = _a.Notes; Posting.Text = _a.Posting;
        Applied.SelectedDate = Dt(_a.AppliedOn); Deadline.SelectedDate = Dt(_a.Deadline); Interview.SelectedDate = Dt(_a.InterviewOn);
        Pick(Mode, _a.WorkMode); Pick(SourceBox, _a.Source); Pick(StageBox, _a.Stage);
        CvBox.Items.Clear();
        foreach (var cv in _s.Current.Cvs) CvBox.Items.Add(cv.Name);
        CvBox.SelectedItem = _s.Current.Cvs.Any(c => c.Name == _a.CvVersion) ? _a.CvVersion : _s.Current.Cvs.FirstOrDefault()?.Name;
        Header(); Fit(); Prep(); Messages(); Files(); History();
    }

    private static void Pick<TV>(ComboBox b, TV v) { foreach (ComboBoxItem i in b.Items) if (Equals(i.Tag, v)) { b.SelectedItem = i; return; } }

    private void Header()
    {
        HCompany.Text = _a.Company.Length > 0 ? _a.Company : T("(no company)", "(şirket yok)");
        HRole.Text = string.Join(" · ", new[] { _a.Role, _a.Location, _a.WorkMode == WorkMode.Unknown ? "" : ModeText(_a.WorkMode) }.Where(x => x.Length > 0));
        var n = _s.Next(_a);
        NextPanel.Visibility = n is null ? Visibility.Collapsed : Visibility.Visible;
        if (n is null) return;
        var late = n.Due < _s.Today;
        NextGlyph.Text = Glyph(n.Kind);
        NextText.Text = T("Next: ", "Sıradaki: ") + $"{StepText(n.Kind)} · {Relative(n.Due, _s.Today)}";
        NextGlyph.Foreground = NextText.Foreground = late ? Critical : Res("AccentTextFillColorPrimaryBrush", "#005FB8");
        OpenLink.IsEnabled = Uri.IsWellFormedUriString(_a.Url, UriKind.Absolute);
    }

    private void Fit()
    {
        var cvText = _s.CvText(_a.CvVersion);
        var fit = Skills.Fit(_a.Skills, cvText);
        _a.Fit = fit?.Score;
        FitBig.Text = fit is null ? "—" : $"%{fit.Score}";
        FitBig.Foreground = fit?.Score switch { >= 75 => Success, < 50 => Critical, _ => Primary };
        FitLabel.Text = T("fit with your CV", "CV'nle uyum");
        SkillChips.Children.Clear();
        foreach (var sk in _a.Skills)
        {
            var has = fit?.Matched.Contains(sk) ?? true;
            var chip = new Border { Child = new TextBlock { Text = (fit is null ? "" : has ? "✓ " : "✕ ") + sk, Foreground = fit is null ? Primary : has ? Success : Critical } };
            chip.SetResourceReference(StyleProperty, "Chip");
            SkillChips.Children.Add(chip);
        }
        FitAdvice.Text = _a.Skills.Count == 0 ? T("No known skills found yet. Paste the posting text below and press Re-read.", "Henüz tanınan beceri yok. İlan metnini aşağıya yapıştırıp yeniden oku.")
            : cvText.Length == 0 ? T("Add your CV in Settings to see how well you match.", "Ne kadar uyduğunu görmek için Ayarlar'dan CV'ni ekle.")
            : fit is { Missing.Count: > 0 } ? T($"If you really have them, add {string.Join(", ", fit.Missing.Take(4))} to your CV in the posting's own words.",
                                               $"Gerçekten varsa {string.Join(", ", fit.Missing.Take(4))} becerilerini ilandaki ifadelerle CV'ne ekle.")
            : T("Your CV covers every skill the posting names.", "CV'n ilandaki tüm becerileri karşılıyor.");
    }

    private void Prep()
    {
        PrepPanel.Children.Clear();
        if (_a.InterviewOn is { } iv)
            PrepPanel.Children.Add(new TextBlock { Text = T($"Interview: {Date(iv)} ({Relative(iv, _s.Today)})", $"Görüşme: {Date(iv)} ({Relative(iv, _s.Today)})"), FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 14) });
        foreach (var sec in InterviewPrep.For(_a, Turkish))
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = sec.Title, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
            foreach (var item in sec.Items)
                sp.Children.Add(new CheckBox { Content = new TextBlock { Text = item, TextWrapping = TextWrapping.Wrap, FontSize = 13 }, Margin = new Thickness(0, 3, 0, 3) });
            var card = new Border { Child = sp, Padding = new Thickness(18, 14, 18, 12), Margin = new Thickness(0, 0, 0, 12) };
            card.SetResourceReference(StyleProperty, "Card");
            PrepPanel.Children.Add(card);
        }
    }

    private void Messages()
    {
        MsgPanel.Children.Clear();
        var drafts = Templates.For(_a, _msgTr);
        var preferred = _s.Next(_a) is { } n ? Templates.IndexFor(n.Kind) : null;
        foreach (var (d, i) in drafts.Select((d, i) => (d, i)).OrderBy(x => x.i == preferred ? 0 : 1))
        {
            var body = new TextBox { Text = d.Body, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MinHeight = 120, Margin = new Thickness(0, 8, 0, 0) };
            var copy = new Button { Content = T("Copy", "Kopyala"), Padding = new Thickness(12, 4, 12, 4) };
            copy.Click += (_, _) => { Clipboard.SetText($"{d.Subject}\n\n{body.Text}"); copy.Content = T("Copied ✓", "Kopyalandı ✓"); };
            var head = new DockPanel();
            DockPanel.SetDock(copy, Dock.Right);
            head.Children.Add(copy);
            var titles = new StackPanel();
            titles.Children.Add(new TextBlock { Text = d.Title + (i == preferred ? T(" · suggested now", " · şimdi önerilen") : ""), FontSize = 14, FontWeight = FontWeights.SemiBold });
            titles.Children.Add(new TextBlock { Text = T("Subject: ", "Konu: ") + d.Subject, FontSize = 12, Foreground = Secondary, Margin = new Thickness(0, 2, 0, 0) });
            head.Children.Add(titles);
            var sp = new StackPanel(); sp.Children.Add(head); sp.Children.Add(body);
            var card = new Border { Child = sp, Padding = new Thickness(18, 14, 18, 14), Margin = new Thickness(0, 0, 0, 12) };
            card.SetResourceReference(StyleProperty, "Card");
            MsgPanel.Children.Add(card);
        }
    }

    private void Files()
    {
        FileList.Items.Clear();
        if (_s.IsDemo || _a.Folder.Length == 0) return;
        var dir = Path.Combine(_s.Store.FilesRoot, _a.Folder);
        if (!Directory.Exists(dir)) return;
        foreach (var f in Directory.GetFiles(dir).OrderBy(x => x))
        {
            var b = new Button { Content = Path.GetFileName(f), HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 0, 4) };
            b.Click += (_, _) => Shell(f);
            FileList.Items.Add(b);
        }
    }

    private void History()
    {
        HistoryList.Items.Clear();
        foreach (var h in _a.History.OrderByDescending(h => h.On))
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            row.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = StageBrush(h.Stage), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(new TextBlock { Text = StageText(h.Stage), FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 0, 0, 0), Width = 120 });
            row.Children.Add(new TextBlock { Text = Date(h.On), FontSize = 13, Foreground = Secondary });
            HistoryList.Items.Add(row);
        }
        if (_a.FollowUps > 0)
            HistoryList.Items.Add(new TextBlock { Text = T($"Followed up {_a.FollowUps}×, last on {Date(_a.LastContact)}", $"{_a.FollowUps} kez takip edildi, son: {Date(_a.LastContact)}"), FontSize = 12, Foreground = Secondary });
    }

    private void SaveFields()
    {
        _a.Company = Company.Text.Trim(); _a.Role = Role.Text.Trim(); _a.Location = Location.Text.Trim(); _a.Salary = Salary.Text.Trim();
        _a.Url = Url.Text.Trim(); _a.Contact = Contact.Text.Trim(); _a.Notes = Notes.Text; _a.Posting = Posting.Text;
        _a.WorkMode = (WorkMode)((ComboBoxItem)Mode.SelectedItem).Tag; _a.Source = (Source)((ComboBoxItem)SourceBox.SelectedItem).Tag;
        _a.AppliedOn = Do(Applied.SelectedDate); _a.Deadline = Do(Deadline.SelectedDate); _a.InterviewOn = Do(Interview.SelectedDate);
        _s.Save();
    }

    private void OnStage(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || StageBox.SelectedItem is not ComboBoxItem { Tag: Stage st }) return;
        _a.MoveTo(st, _s.Today);
        Applied.SelectedDate = Dt(_a.AppliedOn);
        if (st == Stage.Interview && _a.InterviewOn is null) { Tabs.SelectedIndex = 0; Interview.Focus(); }
        Header(); History(); Messages();
    }

    private void OnCv(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        _a.CvVersion = CvBox.SelectedItem as string ?? "";
        Fit();
    }

    private void OnRescan(object sender, RoutedEventArgs e)
    {
        _a.Posting = Posting.Text;
        _a.Skills = Skills.Find(Role.Text + "\n" + Posting.Text);
        if (_a.Deadline is null && PostingParser.DeadlineFrom(Posting.Text) is { } d) { _a.Deadline = d; Deadline.SelectedDate = Dt(d); }
        Fit(); Prep();
    }

    private void OnLang(object sender, SelectionChangedEventArgs e)
    {
        _msgTr = LangBox.SelectedIndex == 0;
        if (!_loading) Messages();
    }

    private void OnOpenLink(object sender, RoutedEventArgs e) { if (Uri.IsWellFormedUriString(Url.Text.Trim(), UriKind.Absolute)) Shell(Url.Text.Trim()); }

    private void OnOpenFolder(object sender, RoutedEventArgs e) => Shell(_s.Store.FolderFor(_a));

    private void OnAddFile(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Multiselect = true, Title = T("Add files to this application", "Bu başvuruya dosya ekle") };
        if (dlg.ShowDialog(this) != true) return;
        var dir = _s.Store.FolderFor(_a);
        foreach (var f in dlg.FileNames) File.Copy(f, Path.Combine(dir, Path.GetFileName(f)), overwrite: true);
        _s.Save();
        FilesStatus.Text = T($"{dlg.FileNames.Length} file(s) copied into the folder.", $"{dlg.FileNames.Length} dosya klasöre kopyalandı.");
        Files();
    }

    private async void OnToPdf(object sender, RoutedEventArgs e)
    {
        var dir = _s.Store.FolderFor(_a);
        var docs = Directory.GetFiles(dir).Where(f => f.EndsWith(".docx", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".doc", StringComparison.OrdinalIgnoreCase)).ToList();
        if (docs.Count == 0) { FilesStatus.Text = T("No Word files in this folder yet. Add one first.", "Bu klasörde henüz Word dosyası yok. Önce bir dosya ekle."); return; }
        ToPdf.IsEnabled = false; FilesStatus.Text = T("Converting with Microsoft Word…", "Microsoft Word ile dönüştürülüyor…");
        var (ok, error) = await Task.Run(() => WordPdf.Convert(docs));
        ToPdf.IsEnabled = true;
        FilesStatus.Text = error is null ? T($"{ok} PDF(s) created.", $"{ok} PDF oluşturuldu.") : T($"Couldn't convert: {error}", $"Dönüştürülemedi: {error}");
        Files();
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        var r = MessageBox.Show(this, T($"Delete {_a.Company} — {_a.Role}? Its files stay in the folder.", $"{_a.Company} — {_a.Role} silinsin mi? Dosyaları klasörde kalır."),
                                T("Delete application", "Başvuruyu sil"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (r != MessageBoxResult.Yes) return;
        _deleted = true;
        _s.Remove(_a);
        Close();
    }

    private static void Shell(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
}

/// <summary>Converts Word files to PDF with the installed Microsoft Word (COM automation), next to the originals.</summary>
internal static class WordPdf
{
    public static (int Ok, string? Error) Convert(IEnumerable<string> files)
    {
        var type = Type.GetTypeFromProgID("Word.Application");
        if (type is null) return (0, T("Microsoft Word is not installed.", "Microsoft Word kurulu değil."));
        dynamic? word = null;
        var ok = 0;
        try
        {
            word = Activator.CreateInstance(type)!;
            word.Visible = false;
            foreach (var f in files)
            {
                dynamic doc = word.Documents.Open(f, ReadOnly: true, Visible: false);
                doc.ExportAsFixedFormat(Path.ChangeExtension(f, ".pdf"), 17); // wdExportFormatPDF
                doc.Close(false);
                ok++;
            }
            return (ok, null);
        }
        catch (Exception ex) { return (ok, ex.Message); }
        finally { try { word?.Quit(false); } catch (Exception) { } }
    }
}
