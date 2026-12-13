using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rota.Core;

/// <summary>What could be read from a job posting. Every field may be empty.</summary>
public sealed class ParsedPosting
{
    public string Company { get; set; } = "";
    public string Role { get; set; } = "";
    public string Location { get; set; } = "";
    public WorkMode WorkMode { get; set; }
    public Source Source { get; set; }
    public DateOnly? Deadline { get; set; }
    public string Url { get; set; } = "";
    public string Text { get; set; } = "";
    public List<string> Skills { get; set; } = [];
}

/// <summary>
/// Reads a posting from a page's HTML (schema.org JobPosting JSON-LD first, then meta tags and the title)
/// or from pasted plain text. No network here: the app fetches the page and hands the HTML in.
/// </summary>
public static partial class PostingParser
{
    public static Source SourceFromUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return Source.Other;
        var h = u.Host.ToLowerInvariant();
        if (h.Contains("linkedin.")) return Source.LinkedIn;
        if (h.Contains("kariyer.net")) return Source.KariyerNet;
        if (h.Contains("greenhouse") || h.Contains("lever.co") || h.Contains("workable") || h.Contains("smartrecruiters")
            || h.Contains("myworkdayjobs") || h.StartsWith("careers.") || h.StartsWith("jobs.") || u.AbsolutePath.Contains("career"))
            return Source.CompanySite;
        return Source.Other;
    }

    public static ParsedPosting FromHtml(string html, string url)
    {
        var p = new ParsedPosting { Url = url, Source = SourceFromUrl(url) };
        foreach (Match m in JsonLd().Matches(html))
        {
            try
            {
                using var doc = JsonDocument.Parse(WebUtility.HtmlDecode(m.Groups[1].Value.Trim()));
                if (FindPosting(doc.RootElement) is { } jp) { Fill(p, jp); break; }
            }
            catch (JsonException) { }
        }

        if (p.Role.Length == 0)
        {
            var t = TitleTag().Match(html);
            var title = Meta(html, "og:title") ?? (t.Success ? WebUtility.HtmlDecode(t.Groups[1].Value).Trim() : "");
            SplitTitle(title, p);
        }
        if (p.Text.Length == 0) p.Text = Meta(html, "og:description") ?? Meta(html, "description") ?? PlainText(BodyTag().Match(html).Value);
        p.Text = p.Text.Trim();
        Enrich(p);
        return p;
    }

    public static ParsedPosting FromText(string text)
    {
        var p = new ParsedPosting { Text = text.Trim() };
        var url = UrlRx().Match(text);
        if (url.Success) { p.Url = url.Value; p.Source = SourceFromUrl(url.Value); }
        var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

        foreach (var l in lines)
        {
            var kv = FieldRx().Match(l);
            if (!kv.Success) continue;
            var key = kv.Groups[1].Value.ToLowerInvariant(); var val = kv.Groups[2].Value.Trim();
            if (key is "şirket" or "firma" or "company" or "employer" && p.Company.Length == 0) p.Company = val;
            else if (key is "pozisyon" or "position" or "role" or "title" or "unvan" && p.Role.Length == 0) p.Role = val;
            else if (key is "lokasyon" or "konum" or "şehir" or "location" && p.Location.Length == 0) p.Location = val;
        }
        if (p.Role.Length == 0 && lines.Count > 0 && lines[0].Length <= 90 && !lines[0].StartsWith("http")) SplitTitle(lines[0], p);
        if (p.Company.Length == 0 && lines.Count > 1 && lines[1].Length <= 60 && !lines[1].Contains(':') && !lines[1].StartsWith("http")) p.Company = lines[1];
        Enrich(p);
        return p;
    }

    private static void Enrich(ParsedPosting p)
    {
        if (p.WorkMode == WorkMode.Unknown) p.WorkMode = ModeFrom(p.Text + " " + p.Location + " " + p.Role);
        p.Deadline ??= DeadlineFrom(p.Text);
        p.Skills = Skills.Find(p.Role + "\n" + p.Text);
    }

    // "Backend Developer - Contoso", "Contoso hiring Backend Developer in İstanbul | LinkedIn"
    private static void SplitTitle(string title, ParsedPosting p)
    {
        title = SiteSuffix().Replace(title, "").Trim();
        var hiring = HiringRx().Match(title);
        if (hiring.Success)
        {
            p.Company = hiring.Groups[1].Value.Trim(); p.Role = hiring.Groups[2].Value.Trim();
            if (hiring.Groups[3].Success && p.Location.Length == 0) p.Location = hiring.Groups[3].Value.Trim();
            return;
        }
        var parts = title.Split([" - ", " – ", " — ", " | ", " at ", " @ "], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        p.Role = parts.Length > 0 ? parts[0] : title;
        if (parts.Length > 1 && p.Company.Length == 0) p.Company = parts[1];
    }

    private static JsonElement? FindPosting(JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (var x in e.EnumerateArray()) if (FindPosting(x) is { } f) return f;
                return null;
            case JsonValueKind.Object:
                if (e.TryGetProperty("@type", out var t) && (t.ValueKind == JsonValueKind.String ? t.GetString() == "JobPosting"
                    : t.ValueKind == JsonValueKind.Array && t.EnumerateArray().Any(x => x.GetString() == "JobPosting"))) return e;
                if (e.TryGetProperty("@graph", out var g)) return FindPosting(g);
                return null;
            default: return null;
        }
    }

    private static void Fill(ParsedPosting p, JsonElement jp)
    {
        p.Role = Str(jp, "title");
        if (jp.TryGetProperty("hiringOrganization", out var org)) p.Company = org.ValueKind == JsonValueKind.String ? org.GetString() ?? "" : Str(org, "name");
        if (jp.TryGetProperty("jobLocation", out var loc))
        {
            var first = loc.ValueKind == JsonValueKind.Array ? loc.EnumerateArray().FirstOrDefault() : loc;
            if (first.ValueKind == JsonValueKind.Object && first.TryGetProperty("address", out var adr))
                p.Location = adr.ValueKind == JsonValueKind.String ? adr.GetString() ?? "" : FirstNonEmpty(Str(adr, "addressLocality"), Str(adr, "addressRegion"), Str(adr, "addressCountry"));
        }
        if (Str(jp, "jobLocationType").Contains("TELECOMMUTE", StringComparison.OrdinalIgnoreCase)) p.WorkMode = WorkMode.Remote;
        if (DateTime.TryParse(Str(jp, "validThrough"), CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var vt)) p.Deadline = DateOnly.FromDateTime(vt);
        p.Text = PlainText(WebUtility.HtmlDecode(Str(jp, "description")));
    }

    public static WorkMode ModeFrom(string text)
    {
        var t = text.ToLower(CultureInfo.GetCultureInfo("tr-TR"));
        if (t.Contains("hibrit") || t.Contains("hybrid")) return WorkMode.Hybrid;
        if (t.Contains("uzaktan") || t.Contains("remote") || t.Contains("evden çalışma")) return WorkMode.Remote;
        if (t.Contains("ofisten") || t.Contains("on-site") || t.Contains("onsite") || t.Contains("iş yerinde")) return WorkMode.OnSite;
        return WorkMode.Unknown;
    }

    /// <summary>A date written next to a deadline word ("Son başvuru: 15.03.2026", "Apply by 2026-03-15").</summary>
    public static DateOnly? DeadlineFrom(string text)
    {
        var m = DeadlineRx().Match(text);
        if (!m.Success) return null;
        string[] formats = ["d.M.yyyy", "dd.MM.yyyy", "d/M/yyyy", "dd/MM/yyyy", "yyyy-MM-dd", "d MMMM yyyy", "MMMM d, yyyy", "d MMM yyyy"];
        var v = m.Groups[1].Value.Trim();
        foreach (var c in new[] { CultureInfo.GetCultureInfo("tr-TR"), CultureInfo.InvariantCulture })
            if (DateOnly.TryParseExact(v, formats, c, DateTimeStyles.AllowWhiteSpaces, out var d)) return d;
        return null;
    }

    public static string PlainText(string html)
    {
        var s = BreakTags().Replace(html, "\n");
        s = WebUtility.HtmlDecode(AnyTag().Replace(s, ""));
        s = Spaces().Replace(s, " ");
        return BlankLines().Replace(s, "\n\n").Trim();
    }

    private static string? Meta(string html, string name)
    {
        var m = Regex.Match(html, $@"<meta[^>]+(?:property|name)\s*=\s*[""']{Regex.Escape(name)}[""'][^>]*content\s*=\s*[""']([^""']*)[""']", RegexOptions.IgnoreCase);
        if (!m.Success) m = Regex.Match(html, $@"<meta[^>]+content\s*=\s*[""']([^""']*)[""'][^>]*(?:property|name)\s*=\s*[""']{Regex.Escape(name)}[""']", RegexOptions.IgnoreCase);
        return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value).Trim() : null;
    }

    private static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static string FirstNonEmpty(params string[] s) => s.FirstOrDefault(x => x.Length > 0) ?? "";

    [GeneratedRegex(@"<script[^>]*application/ld\+json[^>]*>(.*?)</script>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex JsonLd();
    [GeneratedRegex(@"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex TitleTag();
    [GeneratedRegex(@"<body.*?</body>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex BodyTag();
    [GeneratedRegex(@"<(script|style)[^>]*>.*?</\1>|<[^>]+>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex AnyTag();
    [GeneratedRegex(@"<br\s*/?>|</p>|</li>|</h\d>|</div>", RegexOptions.IgnoreCase)] private static partial Regex BreakTags();
    [GeneratedRegex(@"[ \t ]+")] private static partial Regex Spaces();
    [GeneratedRegex(@"\n\s*\n+")] private static partial Regex BlankLines();
    [GeneratedRegex(@"https?://\S+")] private static partial Regex UrlRx();
    [GeneratedRegex(@"^(şirket|firma|company|employer|pozisyon|position|role|title|unvan|lokasyon|konum|şehir|location)\s*[:：]\s*(.+)$", RegexOptions.IgnoreCase)] private static partial Regex FieldRx();
    [GeneratedRegex(@"\s*[|\-–]\s*(LinkedIn|Kariyer\.net|Indeed|Glassdoor|Secret CV|Yenibiris).*$", RegexOptions.IgnoreCase)] private static partial Regex SiteSuffix();
    [GeneratedRegex(@"^(.+?)\s+(?:hiring|işe alıyor)\s+(.+?)(?:\s+in\s+(.+))?$", RegexOptions.IgnoreCase)] private static partial Regex HiringRx();
    [GeneratedRegex(@"(?:son başvuru(?: tarihi)?|son tarih|başvuru bitiş|deadline|apply by|closing date)\s*[:：]?\s*([0-9]{1,4}[./\-][0-9]{1,2}[./\-][0-9]{2,4}|\d{1,2}\s+\p{L}+\s+\d{4}|\p{L}+\s+\d{1,2},\s*\d{4})", RegexOptions.IgnoreCase)] private static partial Regex DeadlineRx();
}
