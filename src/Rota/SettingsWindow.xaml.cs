using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Rota.Core;
using static Rota.Ui;

namespace Rota;

public partial class SettingsWindow : Window
{
    private readonly State _s;
    private bool _loading = true;

    internal SettingsWindow(State s)
    {
        _s = s;
        InitializeComponent();
        Title = Heading.Text = T("Settings", "Ayarlar");
        CvTitle.Text = T("Your CVs", "CV'lerin");
        CvHelp.Text = T("Rota compares each posting with your CV to show fit and missing keywords. Keep one per direction (e.g. Backend, General) to see which gets more replies.",
                        "Rota her ilanı CV'nle karşılaştırıp uyumu ve eksik anahtar kelimeleri gösterir. Her yön için bir tane tut (ör. Backend, Genel); hangisinin daha çok yanıt aldığını görürsün.");
        CvFromFile.Content = T("Add from file (.pdf, .docx, .txt)…", "Dosyadan ekle (.pdf, .docx, .txt)…");
        CvPaste.Content = T("Paste from clipboard", "Panodan yapıştır");
        GoalTitle.Content = T("Weekly _goal", "Haftalık _hedef");
        GoalHelp.Text = T("Applications per week. A steady, realistic rhythm beats bursts.", "Haftalık başvuru sayısı. Düzenli ve gerçekçi bir ritim, ani patlamalardan iyidir.");
        for (var i = 1; i <= 20; i++) GoalBox.Items.Add(i);
        GoalBox.SelectedItem = _s.Current.Settings.WeeklyGoal;
        DataTitle.Text = T("Your data", "Verilerin");
        DataHelp.Text = T($"Everything is stored on this computer in {State.DataFolder}. A copy is kept every day for 14 days.",
                          $"Her şey bu bilgisayarda, {State.DataFolder} içinde tutulur. Her gün bir kopya alınır, 14 gün saklanır.");
        OpenData.Content = T("Open data folder", "Veri klasörünü aç");
        Backup.Content = T("Save a backup (.zip)…", "Yedek kaydet (.zip)…");
        Import.Content = T("Import from Başvuru Takip", "Başvuru Takip'ten içe aktar");
        Import.Visibility = File.Exists(LegacyImport.DefaultPath) ? Visibility.Visible : Visibility.Collapsed;
        MailTitle.Text = T("Status from email", "E-postadan durum");
        MailHelp.Text = T("Drag a saved email (.eml) from Outlook or your mail app onto Rota. It reads it on this computer and suggests the new status — nothing is sent anywhere.",
                          "Kaydedilmiş bir e-postayı (.eml) Outlook'tan ya da posta uygulamandan Rota'ya sürükle. Bu bilgisayarda okur ve yeni durumu önerir; hiçbir yere bir şey gönderilmez.");
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        About.Text = $"Rota {v?.Major}.{v?.Minor}.{v?.Build} · " + T("Private and local-first. No account, no cloud, no tracking.", "Gizli ve yerel. Hesap yok, bulut yok, takip yok.");
        if (_s.IsDemo) { CvFromFile.IsEnabled = CvPaste.IsEnabled = Backup.IsEnabled = Import.IsEnabled = false; DataStatus.Text = T("Leave sample mode to change these.", "Bunları değiştirmek için örnek moddan çık."); }
        RenderCvs();
        _loading = false;
        PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Close(); };
    }

    private void RenderCvs()
    {
        CvList.Items.Clear();
        if (_s.Current.Cvs.Count == 0)
            CvList.Items.Add(new TextBlock { Text = T("No CV yet.", "Henüz CV yok."), FontSize = 13, Foreground = Secondary, Margin = new Thickness(0, 0, 0, 8) });
        foreach (var cv in _s.Current.Cvs.ToList())
        {
            var remove = new Button { Content = T("Remove", "Kaldır"), Padding = new Thickness(10, 3, 10, 3), IsEnabled = !_s.IsDemo };
            remove.Click += (_, _) => { _s.Current.Cvs.Remove(cv); RescoreAll(); RenderCvs(); };
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);
            var skills = Skills.Find(cv.Text);
            var info = new StackPanel();
            info.Children.Add(new TextBlock { Text = cv.Name, FontSize = 13, FontWeight = FontWeights.SemiBold });
            info.Children.Add(new TextBlock { Text = skills.Count == 0 ? T("No known skills found", "Tanınan beceri yok") : string.Join(", ", skills), FontSize = 12, Foreground = Secondary, TextTrimming = TextTrimming.CharacterEllipsis });
            row.Children.Add(info);
            CvList.Items.Add(row);
        }
    }

    private void AddCv(string name, string text)
    {
        name = name.Trim().Length == 0 ? T("CV", "CV") : name.Trim();
        var unique = name; var n = 2;
        while (_s.Current.Cvs.Any(c => c.Name == unique)) unique = $"{name} {n++}";
        _s.Current.Cvs.Add(new CvProfile { Name = unique, Text = text });
        RescoreAll();
        RenderCvs();
    }

    private void RescoreAll()
    {
        foreach (var a in _s.Apps) _s.Rescore(a);
        _s.Save();
    }

    private void OnCvFile(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = T("CV (*.pdf;*.docx;*.txt;*.md)|*.pdf;*.docx;*.txt;*.md", "CV (*.pdf;*.docx;*.txt;*.md)|*.pdf;*.docx;*.txt;*.md") };
        if (dlg.ShowDialog(this) != true) return;
        try { AddCv(Path.GetFileNameWithoutExtension(dlg.FileName), Store.ReadText(dlg.FileName)); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Xml.XmlException)
        { DataStatus.Text = T($"Couldn't read the file: {ex.Message}", $"Dosya okunamadı: {ex.Message}"); }
    }

    private void OnCvPaste(object sender, RoutedEventArgs e)
    {
        if (!Clipboard.ContainsText()) { DataStatus.Text = T("The clipboard has no text. Copy your CV's text first.", "Panoda metin yok. Önce CV metnini kopyala."); return; }
        AddCv(T("Pasted CV", "Yapıştırılan CV"), Clipboard.GetText());
    }

    private void OnGoal(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || GoalBox.SelectedItem is not int g) return;
        _s.Current.Settings.WeeklyGoal = g;
        _s.Save();
    }

    private void OnOpenData(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(State.DataFolder);
        Process.Start(new ProcessStartInfo(State.DataFolder) { UseShellExecute = true });
    }

    private void OnBackup(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { FileName = $"Rota-{DateTime.Now:yyyy-MM-dd}.zip", Filter = "Zip (*.zip)|*.zip" };
        if (dlg.ShowDialog(this) != true) return;
        _s.Save();
        if (File.Exists(dlg.FileName)) File.Delete(dlg.FileName);
        ZipFile.CreateFromDirectory(State.DataFolder, dlg.FileName);
        DataStatus.Text = T("Backup saved.", "Yedek kaydedildi.");
    }

    private void OnImport(object sender, RoutedEventArgs e) => DataStatus.Text = ImportLegacy(_s, this);

    internal static string ImportLegacy(State s, Window owner)
    {
        try
        {
            if (s.IsDemo) s.ExitDemo();
            var added = LegacyImport.Read(File.ReadAllText(LegacyImport.DefaultPath), s.Data.Applications);
            foreach (var a in added) { s.Data.Applications.Add(a); s.Rescore(a); }
            s.Save();
            var msg = added.Count == 0 ? T("Everything was already imported.", "Hepsi zaten içe aktarılmıştı.") : T($"{added.Count} application(s) imported.", $"{added.Count} başvuru içe aktarıldı.");
            if (owner is MainWindow) MessageBox.Show(owner, msg, "Rota", MessageBoxButton.OK, MessageBoxImage.Information);
            return msg;
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
        {
            return T($"Import failed: {ex.Message}", $"İçe aktarılamadı: {ex.Message}");
        }
    }
}
