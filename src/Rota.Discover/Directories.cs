using System.Text.RegularExpressions;

namespace Rota.Discover;

/// <summary>A company found in a directory, before it is merged into the employer list.</summary>
public sealed record Found(string Name, string Website, string Where, string From);

/// <summary>
/// Sources of NEW workplaces, so a factory or hospital that opens next month is watched from its first posting:
/// a numbered company directory (members get rising numbers, so the next numbers are the newest firms),
/// member lists of industrial zones, and every nearby company that posts any job on a board. Addresses come from the settings.
/// </summary>
public static partial class Directories
{
    /// <summary>Reads one member page of a numbered directory (title, "İnternet Sitesi", "Adres"). Null when the number is unused.</summary>
    public static Found? ParseMember(string html, string from)
    {
        var doc = Html.Parse(html);
        var heads = doc.QuerySelectorAll("h1,h2,h3").Select(h => Text.Squash(h.TextContent)).Where(t => t.Length > 2).ToList();
        var name = heads.FirstOrDefault(h => !h.Contains("Rehberi") && !h.Contains("Firma Bilgileri") && !h.Contains("İletişim"));
        if (name is null) return null;
        var text = Html.VisibleText(Html.Parse(html), 20000).Replace("\n", " | ");
        string Field(string label)
        {
            var i = text.IndexOf(label, StringComparison.Ordinal);
            if (i < 0) return "";
            var rest = text[(i + label.Length)..].TrimStart(' ', '|', ':');
            var end = rest.IndexOf(" | ", StringComparison.Ordinal);
            return Text.Squash(end >= 0 ? rest[..end] : rest);
        }
        var web = Field("İnternet Sitesi");
        if (web.Length > 0 && !web.StartsWith("http", StringComparison.OrdinalIgnoreCase)) web = "http://" + web;
        if (!Uri.TryCreate(web, UriKind.Absolute, out var u) || !u.Host.Contains('.')) web = "";
        else web = $"{u.Scheme}://{u.Host}/";
        return new Found(name, web, Field("Adres"), from);
    }

    /// <summary>Companies on a zone's member page: outside links with a name, and company-like names without a link.</summary>
    public static List<Found> ParseZoneList(string html, string pageUrl)
    {
        var doc = Html.Parse(html);
        // Menus and footers carry partner and web-agency links, not members.
        foreach (var e in doc.QuerySelectorAll("header,footer,nav").ToList()) e.Remove();
        var list = new List<Found>();
        var seen = new HashSet<string>();
        foreach (var l in Html.Links(doc, pageUrl))
        {
            var host = Text.Host(l.Url);
            if (Careers.SameSite(l.Url, pageUrl) || Careers.IsBoardOrSocial(l.Url) || host.EndsWith(".org.tr") || host.EndsWith(".gov.tr")
                || host.EndsWith(".bel.tr") || host is "goo.gl" or "bit.ly" or "maps.app.goo.gl" || host.Contains("maps.")) continue;
            var ft = Text.Fold(l.Text);
            var generic = ft.Contains(" bilgi") || ft.Contains(" detay") || ft.Contains(" goster") || ft.Contains(" web") || ft.Contains(" tikla") || ft.Contains(" incele") || ft.Contains(" ziyaret");
            var name = !generic && l.Text.Length is > 2 and < 100 && !l.Text.Contains("www.") && !l.Text.StartsWith("http") ? l.Text : Text.Domain(l.Url);
            var site = Uri.TryCreate(l.Url, UriKind.Absolute, out var u) ? $"{u.Scheme}://{u.Host}/" : "";
            if (seen.Add(Text.Domain(l.Url))) list.Add(new Found(name, site, "", "OSB listesi"));
        }
        foreach (var (t, _, _) in Html.TitleCandidates(doc, pageUrl))
            if (CompanySuffix().IsMatch(t) && t.Length < 110 && !Text.Fold(t).Contains(" mah") && !Text.Fold(t).Contains(" organize sanayi bolge") && !t.Contains('/') && seen.Add(Text.Fold(t)))
                list.Add(new Found(t, "", "", "OSB listesi"));
        return list;
    }

    /// <summary>The company of any nearby posting on a board (not only IT): a company that hires is a company to watch.</summary>
    public static string? CompanyOnCard(LinkItem link, AvSettings s)
    {
        var card = string.Join(" | ", link.Lines);
        if (Classifier.NearPlace(card, s) is null || Classifier.IsForDisabled(card)) return null;
        var lines = link.Lines.Where(l => l.Length is > 2 and < 90).ToList();
        var company = lines.FirstOrDefault(l => CompanySuffix().IsMatch(l));
        if (company is null) return null;
        var f = Text.Fold(company);
        if (f.Contains(" insan kaynak") || f.Contains(" istihdam") || f.Contains(" danismanlik") || f.Contains(" outsourcing")) return null;
        return company;
    }

    [GeneratedRegex(@"(A\.?\s?Ş\.?|A\.?\s?S\.?$|LTD|Ltd|ŞTİ|Şti|SAN\.|San\.|Sanayi|SANAYİ|TİC\.|Tic\.|Ticaret|TİCARET|Holding|HOLDİNG|Hastane|HASTANE|Fabrika|Anonim|Limited)")]
    private static partial Regex CompanySuffix();
}
