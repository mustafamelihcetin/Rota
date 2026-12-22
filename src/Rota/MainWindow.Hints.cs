using System.Windows;
using Rota.Discover;
using static Rota.Ui;

namespace Rota;

/// <summary>
/// Hints: one short line under the page title saying what to do next on that page. At most one at a time, only when
/// it applies, never in sample mode; ✕ closes it for good, and doing what it says closes it too.
/// </summary>
public partial class MainWindow
{
    private sealed record Hint(string Id, string Text, string? ActionText = null, Action? Act = null);
    private Hint? _hint;

    private Hint? PickHint()
    {
        if (_s.IsDemo || _s.Apps.Count == 0 && TodayTab.IsChecked == true) return null; // the welcome page already guides
        var done = _s.Current.Settings.TipsDone;
        var find = Finder.Data;
        IEnumerable<Hint> candidates =
            TodayTab.IsChecked == true ?
            [
                .. _s.Current.Cvs.Count == 0 ? [new Hint("cv", T("Add your CV to see how well each posting fits you.", "CV'ni ekle, her ilanla uyumunu görürsün."), T("Add CV", "CV ekle"), () => OnSettings(this, new RoutedEventArgs()))] : Array.Empty<Hint>(),
                new Hint("keys", T("Ctrl+K searches, Ctrl+N adds an application.", "Ctrl+K ile ara, Ctrl+N ile yeni başvuru ekle.")),
            ]
            : BoardTab.IsChecked == true ? [new Hint("drag", T("Drag a card to another column to change its stage.", "Kartı başka bir sütuna sürükleyerek aşamasını değiştir."))]
            : ListTab.IsChecked == true ? [new Hint("keys", T("Ctrl+K searches, Ctrl+N adds an application.", "Ctrl+K ile ara, Ctrl+N ile yeni başvuru ekle."))]
            : FindTab.IsChecked == true && find.Settings.SetupDone ?
            [
                .. find.Leads.Any(l => l.State != LeadState.Dismissed)
                    ? [new Hint("marks", T("Star the ones you like, hide the rest with ✕; “Add to Rota” puts a job in your list.", "Beğendiğini yıldızla, istemediğini ✕ ile gizle; “Rota'ya ekle” işi başvuru listene alır."))]
                    : Array.Empty<Hint>(),
                .. find.LastScan is not null && !find.Settings.DailyScan
                    ? [new Hint("daily", T("Search by itself every morning? New jobs arrive as a notification.", "Her sabah kendiliğinden arasın mı? Yeni ilanlar bildirim olarak gelir."), T("Turn on", "Aç"),
                        () => { find.Settings.DailyScan = true; Finder.Save(); DailyFind.Ensure(find.Settings); })]
                    : Array.Empty<Hint>(),
            ]
            : [];
        return candidates.FirstOrDefault(h => !done.Contains(h.Id));
    }

    private void UpdateHint()
    {
        if (HintBar is null || _s is null) return;
        _hint = PickHint();
        HintBar.Visibility = _hint is null ? Visibility.Collapsed : Visibility.Visible;
        if (_hint is null) return;
        HintText.Text = _hint.Text;
        HintAction.Content = _hint.ActionText;
        HintAction.Visibility = _hint.Act is null ? Visibility.Collapsed : Visibility.Visible;
        HintClose.ToolTip = T("Don't show again", "Bir daha gösterme");
        AutomationSet(HintClose, T("Don't show again", "Bir daha gösterme"));
    }

    private void CloseHint()
    {
        if (_hint is null) return;
        if (!_s.Current.Settings.TipsDone.Contains(_hint.Id)) _s.Current.Settings.TipsDone.Add(_hint.Id);
        _s.Save();
        UpdateHint();
    }

    private void OnHintAction(object sender, RoutedEventArgs e)
    {
        var act = _hint?.Act;
        CloseHint();
        act?.Invoke();
    }

    private void OnHintClose(object sender, RoutedEventArgs e) => CloseHint();
}
