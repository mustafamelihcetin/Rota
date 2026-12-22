using System.Net;
using System.Text.Json;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Rota.Discover;

public sealed record LinkItem(string Url, string Text, List<string> Lines);

public sealed record Posting(string Title, string Company, string Location, bool Remote, DateOnly? Posted, string Description, string Url, string Logo = "");

/// <summary>Reads links, card texts, visible text and schema.org JobPosting data out of HTML.</summary>
public static class Html
{
    private static readonly HtmlParser Parser = new();

    public static IDocument Parse(string html) => Parser.ParseDocument(html ?? "");

    public static string? Absolute(string baseUrl, string? href)
    {
        if (string.IsNullOrWhiteSpace(href)) return null;
        href = WebUtility.HtmlDecode(href.Trim());
        if (href.StartsWith('#') || href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)
            || href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) || href.StartsWith("tel:", StringComparison.OrdinalIgnoreCase)) return null;
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var b)) return null;
        if (!Uri.TryCreate(b, href, out var u) || (u.Scheme != "http" && u.Scheme != "https")) return null;
        return new UriBuilder(u) { Fragment = "" }.Uri.ToString();
    }

    /// <summary>Every link with its own text and the text lines of the "card" around it.</summary>
    public static List<LinkItem> Links(IDocument doc, string baseUrl)
    {
        var list = new List<LinkItem>();
        var seen = new HashSet<string>();
        foreach (var a in doc.QuerySelectorAll("a[href]"))
        {
            var url = Absolute(baseUrl, a.GetAttribute("href"));
            if (url is null) continue;
            var text = Text.Squash(a.TextContent);
            if (text.Length == 0) text = Text.Squash(a.GetAttribute("title") ?? a.GetAttribute("aria-label") ?? "");
            var key = url + "|" + text;
            if (!seen.Add(key)) continue;
            list.Add(new LinkItem(url, text, CardLines(a)));
        }
        return list;
    }

    /// <summary>Text lines of the smallest ancestor that looks like a listing card (anchor itself if it already holds several lines).</summary>
    public static List<string> CardLines(IElement a)
    {
        IElement box = a;
        var lines = Lines(a);
        for (var i = 0; i < 4 && lines.Count < 3 && box.ParentElement is { } p && p.TagName is not ("BODY" or "UL" or "OL" or "TBODY" or "MAIN"); i++)
        {
            var pl = Lines(p);
            if (string.Join(" ", pl).Length > 700) break;
            // Stop before the box swallows a neighbouring card (it would hold a link to another posting).
            var own = a.GetAttribute("href");
            if (p.QuerySelectorAll("a[href]").Select(x => x.GetAttribute("href")).Where(h => h != own && h != null && h.Length > 1 && !h.StartsWith('#')).Distinct().Count() > 2
                && p.QuerySelectorAll("a[href]").Count(x => x.GetAttribute("href") != own && x.TextContent.Trim().Length > 12) > 0) break;
            box = p; lines = pl;
        }
        return lines;
    }

    private static List<string> Lines(IElement e)
    {
        var lines = new List<string>();
        foreach (var n in e.Descendants().OfType<IText>())
        {
            if (n.ParentElement?.TagName is "SCRIPT" or "STYLE" or "NOSCRIPT") continue;
            var t = Text.Squash(n.Data);
            if (t.Length < 2 || t.Length > 160 || lines.Contains(t)) continue;
            lines.Add(t);
            if (lines.Count >= 14) break;
        }
        return lines;
    }

    /// <summary>Visible text of the page, roughly as a reader sees it.</summary>
    public static string VisibleText(IDocument doc, int max = 40000)
    {
        var body = doc.Body;
        if (body is null) return "";
        foreach (var e in body.QuerySelectorAll("script,style,noscript,svg,template").ToList()) e.Remove();
        var sb = new System.Text.StringBuilder();
        foreach (var n in body.Descendants().OfType<IText>())
        {
            var t = Text.Squash(n.Data);
            if (t.Length == 0) continue;
            sb.Append(t).Append('\n');
            if (sb.Length > max) break;
        }
        return sb.ToString();
    }

    /// <summary>Short texts that could be a job title: headings, list items, table cells, strong text, links.</summary>
    public static IEnumerable<(string Text, string? Url, List<string> Context)> TitleCandidates(IDocument doc, string baseUrl)
    {
        foreach (var e in doc.QuerySelectorAll("h1,h2,h3,h4,h5,li,td,strong,b,a,dt,summary,button,p,span,div"))
        {
            if (e.TagName is "DIV" or "SPAN" or "P" && e.Children.Length > 0) continue; // only leaf blocks
            var t = Text.Squash(e.TextContent);
            if (t.Length < 3 || t.Length > 110) continue;
            // The posting's own link: the element itself, a link around it, or the one link inside it.
            var a = e.TagName == "A" ? e : e.Closest("a") ?? (e.QuerySelectorAll("a[href]") is { Length: 1 } inner ? inner[0] : null);
            string? url = Absolute(baseUrl, a?.GetAttribute("href"));
            yield return (t, url, CardLines(a ?? e));
        }
    }

    public static List<Posting> JobPostings(IDocument doc, string pageUrl)
    {
        var list = new List<Posting>();
        foreach (var s in doc.QuerySelectorAll("script[type='application/ld+json']"))
        {
            try
            {
                using var j = JsonDocument.Parse(s.TextContent.Trim(), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                Walk(j.RootElement, pageUrl, list, 0);
            }
            catch (JsonException) { /* broken markup on the site: ignore this block */ }
        }
        return list;
    }

    private static void Walk(JsonElement e, string pageUrl, List<Posting> list, int depth)
    {
        if (depth > 6) return;
        if (e.ValueKind == JsonValueKind.Array) { foreach (var x in e.EnumerateArray()) Walk(x, pageUrl, list, depth + 1); return; }
        if (e.ValueKind != JsonValueKind.Object) return;
        if (IsType(e, "JobPosting")) { list.Add(ToPosting(e, pageUrl)); return; }
        foreach (var key in new[] { "@graph", "itemListElement", "item", "mainEntity" })
            if (e.TryGetProperty(key, out var inner)) Walk(inner, pageUrl, list, depth + 1);
    }

    private static bool IsType(JsonElement e, string type)
    {
        if (!e.TryGetProperty("@type", out var t)) return false;
        return t.ValueKind == JsonValueKind.String ? t.GetString() == type
            : t.ValueKind == JsonValueKind.Array && t.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.String && x.GetString() == type);
    }

    private static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind switch { JsonValueKind.String => v.GetString() ?? "", JsonValueKind.Object => Str(v, "name"), _ => "" }
            : "";

    private static Posting ToPosting(JsonElement e, string pageUrl)
    {
        var title = Clean(Str(e, "title"));
        var company = e.TryGetProperty("hiringOrganization", out var org) ? Clean(org.ValueKind == JsonValueKind.String ? org.GetString() ?? "" : Str(org, "name")) : "";
        var places = new List<string>();
        if (e.TryGetProperty("jobLocation", out var loc))
            foreach (var l in loc.ValueKind == JsonValueKind.Array ? loc.EnumerateArray().ToList() : [loc])
            {
                if (l.ValueKind != JsonValueKind.Object) continue;
                var addr = l.TryGetProperty("address", out var a) ? a : l;
                if (addr.ValueKind == JsonValueKind.String) { places.Add(addr.GetString() ?? ""); continue; }
                foreach (var k in new[] { "addressLocality", "addressRegion", "streetAddress" })
                    if (Str(addr, k) is { Length: > 0 } v && !places.Contains(v)) places.Add(v);
            }
        var remote = Str(e, "jobLocationType").Contains("TELECOMMUTE", StringComparison.OrdinalIgnoreCase);
        DateOnly? posted = DateTime.TryParse(Str(e, "datePosted"), out var d) ? DateOnly.FromDateTime(d) : null;
        var desc = Clean(Str(e, "description"));
        var url = Str(e, "url");
        // hiringOrganization.logo is a link or an ImageObject; only absolute web links are kept.
        var logo = org.ValueKind == JsonValueKind.Object && org.TryGetProperty("logo", out var lg)
            ? lg.ValueKind == JsonValueKind.String ? lg.GetString() ?? "" : Str(lg, "url") is { Length: > 0 } lu ? lu : Str(lg, "contentUrl")
            : "";
        if (!logo.StartsWith("http", StringComparison.OrdinalIgnoreCase)) logo = "";
        return new Posting(title, company, string.Join(", ", places.Select(Clean).Where(p => p.Length > 0)), remote, posted, desc, url.Length > 0 ? url : pageUrl, logo);
    }

    /// <summary>Strips tags and entities (some sites encode them twice).</summary>
    public static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        for (var i = 0; i < 2 && s.Contains('&'); i++) s = WebUtility.HtmlDecode(s);
        if (s.Contains('<')) s = Parse("<body>" + s.Replace("<br", "\n<br").Replace("</p>", "</p>\n").Replace("</li>", "</li>\n") + "</body>").Body?.TextContent ?? s;
        return string.Join("\n", s.Split('\n').Select(Text.Squash).Where(x => x.Length > 0));
    }
}
