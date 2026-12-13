using System.Windows;
using System.Windows.Controls;
using Rota.Core;
using static Rota.Ui;

namespace Rota;

/// <summary>Shows what a dropped email seems to say and lets the user confirm the status change.</summary>
public partial class EmailWindow : Window
{
    private readonly State _s;

    internal EmailWindow(State s, string eml)
    {
        _s = s;
        InitializeComponent();
        var v = EmailReader.Read(eml, s.Apps);
        Title = Heading.Text = T("Email read", "E-posta okundu");
        Subject.Text = $"{v.Subject}\n{v.From}";
        Verdict.Text = v.Kind switch
        {
            EmailKind.Interview => T("Looks like an interview invitation. 🎉", "Bir görüşme davetine benziyor. 🎉"),
            EmailKind.Offer => T("Looks like an offer. Congratulations!", "Bir teklife benziyor. Tebrikler!"),
            EmailKind.Rejection => T("Looks like a rejection. It's one step closer — the next one is worth it.", "Olumsuz bir yanıta benziyor. Bir adım daha yakınsın; sıradaki buna değer."),
            EmailKind.Received => T("Looks like an automatic receipt. Nothing to change.", "Otomatik bir alındı mesajına benziyor. Değişecek bir şey yok."),
            _ => T("Couldn't tell what this email means. Pick the status yourself.", "Bu e-postanın ne dediği anlaşılamadı. Durumu kendin seç."),
        };
        LApp.Content = T("_Application", "_Başvuru"); LStage.Content = T("_New status", "_Yeni durum");
        ApplyButton.Content = T("Update", "Güncelle"); CancelButton.Content = T("Cancel", "Vazgeç");

        foreach (var a in s.Apps.OrderByDescending(a => JobApplication.IsOpen(a.Stage)).ThenBy(a => a.Company))
            AppBox.Items.Add(new ComboBoxItem { Content = $"{a.Company} — {a.Role}", Tag = a });
        foreach (ComboBoxItem i in AppBox.Items) if (i.Tag == v.Match) AppBox.SelectedItem = i;
        foreach (var st in Enum.GetValues<Stage>()) StageBox.Items.Add(new ComboBoxItem { Content = StageText(st), Tag = st });
        var target = EmailReader.StageFor(v.Kind) ?? v.Match?.Stage ?? Stage.Applied;
        foreach (ComboBoxItem i in StageBox.Items) if ((Stage)i.Tag == target) StageBox.SelectedItem = i;
        ApplyButton.IsEnabled = AppBox.Items.Count > 0;
    }

    private void OnApply(object sender, RoutedEventArgs e)
    {
        if (AppBox.SelectedItem is not ComboBoxItem { Tag: JobApplication a } || StageBox.SelectedItem is not ComboBoxItem { Tag: Stage st }) return;
        a.MoveTo(st, _s.Today);
        a.LastContact = _s.Today;
        _s.Save();
        DialogResult = true;
    }
}
