using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Rota.Core;

namespace Rota;

/// <summary>Shared texts, colours and formatting. Colours that carry meaning always come with text or an icon too.</summary>
internal static class Ui
{
    public static readonly bool Turkish = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr";
    public static string T(string en, string tr) => Turkish ? tr : en;

    // Theme-aware semantic brushes (Fluent), with fallbacks. Used for text, so they keep contrast in light and dark.
    public static Brush Res(string key, string fallback) =>
        Application.Current.TryFindResource(key) as Brush ?? Hex(fallback);
    public static Brush Critical => Res("SystemFillColorCriticalBrush", "#C42B1C");
    public static Brush Caution => Res("SystemFillColorCautionBrush", "#9D5D00");
    public static Brush Success => Res("SystemFillColorSuccessBrush", "#0F7B0F");
    public static Brush Secondary => Res("TextFillColorSecondaryBrush", "#99000000");
    public static Brush Primary => Res("TextFillColorPrimaryBrush", "#E4000000");

    public static Brush Hex(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFrom(hex)!; b.Freeze(); return b; }
    public static Brush Tint(Brush b, byte alpha = 36)
    {
        var c = b is SolidColorBrush s ? s.Color : Colors.Gray;
        var t = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B)); t.Freeze(); return t;
    }

    // Stage dots are graphics (3:1 is enough), and always sit next to the stage name.
    public static Brush StageBrush(Stage s) => s switch
    {
        Stage.Saved => Hex("#8E8E9A"), Stage.Applied => Hex("#4A8FF0"), Stage.Interview => Hex("#E39A2D"),
        Stage.Offer => Hex("#2FA774"), Stage.Rejected => Hex("#D9544D"), _ => Hex("#80808A"),
    };

    public static string StageText(Stage s) => s switch
    {
        Stage.Saved => T("Saved", "Kaydedildi"), Stage.Applied => T("Applied", "Başvuruldu"), Stage.Interview => T("Interview", "Görüşme"),
        Stage.Offer => T("Offer", "Teklif"), Stage.Rejected => T("Rejected", "Olumsuz"), Stage.Withdrawn => T("Withdrawn", "Vazgeçildi"),
        _ => T("Silent", "Sessiz"),
    };

    public static string SourceText(Source s) => s == Source.Referral ? T("Referral", "Referans") : Insights.SourceName(s.ToString(), Turkish);

    public static string ModeText(WorkMode m) => m switch
    {
        WorkMode.OnSite => T("On-site", "Ofisten"), WorkMode.Hybrid => T("Hybrid", "Hibrit"), WorkMode.Remote => T("Remote", "Uzaktan"), _ => "—",
    };

    public static string StepText(NextKind k) => k switch
    {
        NextKind.ApplyBeforeDeadline => T("Apply", "Başvur"),
        NextKind.FollowUp => T("Follow up", "Takip et"),
        NextKind.ThankYou => T("Send a thank-you", "Teşekkür yaz"),
        NextKind.ConsiderSilent => T("Close it?", "Kapatılsın mı?"),
        NextKind.PostingGone => T("Posting removed", "İlan kaldırılmış"),
        NextKind.Prepare => T("Prepare", "Hazırlan"),
        _ => T("Reply to the offer", "Teklife yanıt ver"),
    };

    public static string Glyph(NextKind k) => k switch
    {
        NextKind.FollowUp => "", NextKind.ThankYou => "", NextKind.Prepare => "",
        NextKind.ApplyBeforeDeadline => "", NextKind.ConsiderSilent => "", NextKind.PostingGone => "\uE7BA", _ => "",
    };

    public static string Relative(DateOnly d, DateOnly today)
    {
        var n = d.DayNumber - today.DayNumber;
        return n switch
        {
            0 => T("today", "bugün"), 1 => T("tomorrow", "yarın"), -1 => T("yesterday", "dün"),
            < 0 => T($"{-n} days overdue", $"{-n} gün gecikti"),
            < 7 => T($"in {n} days", $"{n} gün sonra"),
            _ => d.ToString(Turkish ? "d MMM" : "MMM d", CultureInfo.CurrentCulture),
        };
    }

    public static string Date(DateOnly? d) => d?.ToString(Turkish ? "d MMM yyyy" : "MMM d, yyyy", CultureInfo.CurrentCulture) ?? "—";
}
