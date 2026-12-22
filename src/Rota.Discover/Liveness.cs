namespace Rota.Discover;

/// <summary>Whether a posting page says the job is gone (404/410, or the board's own "no longer published" text).</summary>
public static class Liveness
{
    private static readonly string[] GoneWords =
    [
        "ilan yayindan kaldirilmistir", "ilan yayından kaldırılmıştır", "bu ilan yayinda degil", "ilan yayinda degildir",
        "ilanin suresi dolmustur", "ilan suresi dolmus", "basvuruya kapanmistir", "basvurulara kapatilmistir", "ilan kapanmistir",
        "no longer accepting applications", "this job is no longer available", "job has expired", "position has been filled",
    ];

    /// <summary>True only when the page clearly says so; a failed or blocked fetch never counts as gone.</summary>
    public static bool IsGone(Page p)
    {
        if (p.Status is 404 or 410) return true;
        if (!p.Ok) return false;
        var text = Text.Fold(Html.VisibleText(Html.Parse(p.Html), 20000));
        return GoneWords.Any(w => text.Contains(Text.Fold(w)));
    }
}
