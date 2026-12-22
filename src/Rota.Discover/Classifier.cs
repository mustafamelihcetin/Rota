using System.Text.RegularExpressions;

namespace Rota.Discover;

public sealed record Verdict(int Score, List<string> Reasons);

/// <summary>
/// Scores how much a job title (and its text) is an IT job, 0–100. Works on folded Turkish text, so
/// "Bilgi İşlem", "BİLGİ İŞLEM" and "bilgi islem" are the same. Terms starting with a space match a word start
/// ("yazilim" also hits "yazılımcı"); terms ending with a space must be whole words.
/// </summary>
public static partial class Classifier
{
    private static readonly (string Term, int Weight, string Label)[] Terms =
    [
        (" yazilim", 55, "yazılım"), (" bilgi islem", 60, "bilgi işlem"), (" bilgi teknoloji", 60, "bilgi teknolojileri"),
        (" bilisim", 55, "bilişim"), (" bilgisayar muhendis", 65, "bilgisayar mühendisi"), (" bilgisayar programc", 60, "bilgisayar programcılığı"),
        (" bilgisayar teknisyen", 50, "bilgisayar teknisyeni"), (" bilgisayar teknolojileri", 55, "bilgisayar teknolojileri"),
        (" programci", 55, "programcı"), (" developer", 55, "developer"), (" gelistirici", 55, "geliştirici"), (" software", 55, "software"),
        (" sistem yonetici", 55, "sistem yöneticisi"), (" sistem uzman", 50, "sistem uzmanı"), (" sistem admin", 55, "sistem yöneticisi"),
        (" system admin", 55, "system admin"), (" network", 50, "network"), (" ag yonetici", 50, "ağ yöneticisi"), (" ag uzman", 50, "ağ uzmanı"),
        (" siber", 50, "siber güvenlik"), (" cyber", 50, "cyber security"), (" bilgi guvenlig", 50, "bilgi güvenliği"), (" devops", 55, "DevOps"),
        (" veri analist", 45, "veri analisti"), (" data analyst", 45, "data analyst"), (" data engineer", 55, "data engineer"),
        (" veri muhendis", 55, "veri mühendisi"), (" veri bilim", 50, "veri bilimi"), (" data scien", 50, "data science"),
        (" yapay zeka", 45, "yapay zekâ"), (" machine learning", 45, "machine learning"), (" full stack", 55, "full stack"),
        (" fullstack", 55, "full stack"), (" frontend", 55, "frontend"), (" front end", 55, "frontend"), (" backend", 55, "backend"),
        (" back end", 55, "backend"), (" helpdesk", 50, "helpdesk"), (" help desk", 50, "helpdesk"), (" service desk", 45, "service desk"),
        (" it uzman", 60, "IT uzmanı"), (" it specialist", 60, "IT specialist"), (" it support", 60, "IT support"), (" it destek", 60, "IT destek"),
        (" it sorumlu", 60, "IT sorumlusu"), (" it mudur", 55, "IT müdürü"), (" it manager", 55, "IT manager"), (" it sef", 55, "IT şefi"),
        (" it engineer", 60, "IT engineer"), (" it muhendis", 60, "IT mühendisi"), (" it stajyer", 60, "IT stajyeri"), (" it intern", 60, "IT intern"),
        (" information tech", 55, "information technology"), (" bt uzman", 60, "BT uzmanı"), (" bt sorumlu", 60, "BT sorumlusu"),
        (" erp ", 45, "ERP"), (" sap ", 45, "SAP"), (" abap", 55, "ABAP"), (" mes uzman", 45, "MES"), (" rpa ", 45, "RPA"),
        (" veritaban", 50, "veritabanı"), (" database", 50, "database"), (" dba ", 50, "DBA"), (" sql", 40, "SQL"),
        (" web tasarim", 40, "web tasarım"), (" web develop", 55, "web developer"), (" mobil uygulama", 45, "mobil uygulama"),
        (" android", 40, "Android"), (" ios ", 40, "iOS"), (" .net", 45, ".NET"), (" java ", 45, "Java"), (" python", 45, "Python"),
        (" c# ", 45, "C#"), (" javascript", 45, "JavaScript"), (" react", 40, "React"), (" power bi", 40, "Power BI"),
        (" dijital donusum", 40, "dijital dönüşüm"), (" test otomasyon", 45, "test otomasyonu"), (" yazilim test", 55, "yazılım test"),
        (" teknik destek", 20, "teknik destek"), (" bilgisayar", 30, "bilgisayar"), (" scada", 20, "SCADA"), (" plc", 15, "PLC"),
        (" otomasyon", 12, "otomasyon"), (" elektronik", 8, "elektronik"),
    ];

    private static readonly (string Term, int Weight)[] Negatives =
    [
        (" satis", -30), (" muhasebe", -30), (" forklift", -45), (" sofor", -45), (" temizlik", -45), (" garson", -45), (" asci", -45),
        (" guvenlik gorevli", -45), (" kaynakci", -45), (" depo", -20), (" bakim", -15), (" kasiyer", -40), (" reyon", -35),
        (" hemsire", -40), (" bulasik", -45), (" komi ", -45), (" tezgahtar", -40), (" boyaci", -40), (" dikis", -40), (" makineci", -40),
        (" insaat", -20), (" muhasip", -30), (" pazarlama", -25), (" musteri temsilci", -25), (" cagri merkez", -25),
    ];

    /// <summary>Score of a title alone plus a small bonus from the posting text.</summary>
    public static Verdict Score(string title, string? body = null, AvSettings? settings = null)
    {
        if (settings is { IsIt: false }) return ScoreWanted(title, body, settings);
        var t = Text.Fold(title);
        var reasons = new List<string>();
        var weights = new List<int>();

        foreach (var (term, w, label) in Terms)
            if (t.Contains(term) && !reasons.Contains(label)) { reasons.Add(label); weights.Add(w); }
        if (UpperIt().IsMatch(title) && !reasons.Contains("IT")) { reasons.Add("IT"); weights.Add(55); }
        foreach (var extra in settings?.ExtraKeywords ?? [])
        {
            var f = Text.Fold(extra);
            if (f.Trim().Length > 1 && t.Contains(f.TrimEnd()) && !reasons.Contains(extra)) { reasons.Add(extra); weights.Add(55); }
        }

        weights.Sort((a, b) => b.CompareTo(a));
        var score = weights.Count == 0 ? 0 : weights[0] + weights.Skip(1).Take(3).Sum(w => Math.Min(10, w / 4));

        // "Bilgisayar operatörü / kullanabilen" is a skill, not an IT job.
        if (t.Contains(" bilgisayar kullan") || t.Contains(" bilgisayar operator") || t.Contains(" ofis programlari")) score = Math.Min(score, 15);

        foreach (var (term, w) in Negatives)
            if (t.Contains(term)) score += w;
        foreach (var bad in settings?.BlockedWords ?? [])
            if (Text.Fold(bad).Trim().Length > 1 && t.Contains(Text.Fold(bad).TrimEnd())) { score = 0; reasons.Clear(); reasons.Add($"engelli kelime: {bad}"); break; }

        if (!string.IsNullOrWhiteSpace(body) && score > 0)
        {
            var b = Text.Fold(body);
            var hits = Terms.Where(x => x.Weight >= 40 && b.Contains(x.Term)).Select(x => x.Label).Distinct().Take(6).ToList();
            score += Math.Min(20, hits.Count * 4);
            foreach (var h in hits) if (!reasons.Contains(h)) reasons.Add(h);
        }
        else if (!string.IsNullOrWhiteSpace(body) && score == 0)
        {
            // A vague title ("Uzman", "Sorumlu") with a clearly IT body still deserves a look.
            var b = Text.Fold(body);
            var hits = Terms.Where(x => x.Weight >= 50 && b.Contains(x.Term)).Select(x => x.Label).Distinct().ToList();
            if (hits.Count >= 2) { score = 30 + Math.Min(15, hits.Count * 3); reasons.AddRange(hits.Take(4)); }
        }

        return new Verdict(Math.Clamp(score, 0, 100), reasons);
    }

    /// <summary>Postings reserved for disabled applicants (engelli kadrosu), incl. kariyer.net's "accessible" badge and agencies like "Engelsiz İK".</summary>
    public static bool IsForDisabled(string? text)
    {
        var f = Text.Fold(text);
        return f.Contains(" engelli") || f.Contains(" engelsiz") || f.Contains(" accessible ") || f.Contains(" ozel politika kapsam")
               || f.Contains(" disabled ") || f.Contains(" saglik kurulu raporu olan");
    }

    /// <summary>
    /// Scoring for a field the user described with phrases ("tarih öğretmeni", "müze görevlisi"): a phrase in the title,
    /// or all of its words in any order, is a match; the posting text adds a little.
    /// </summary>
    private static Verdict ScoreWanted(string title, string? body, AvSettings s)
    {
        var t = Text.Fold(title);
        var reasons = new List<string>();
        var weights = new List<int>();
        foreach (var w in s.Wanted.Concat(s.ExtraKeywords).Distinct())
        {
            var f = Text.Fold(w).Trim();
            if (f.Length < 2) continue;
            var words = f.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (t.Contains(" " + f)) { reasons.Add(w); weights.Add(70); }
            else if (words.Length > 1 && words.All(x => t.Contains(" " + StemOf(x)))) { reasons.Add(w); weights.Add(55); }
        }
        weights.Sort((a, b) => b.CompareTo(a));
        var score = weights.Count == 0 ? 0 : weights[0] + weights.Skip(1).Take(2).Sum(_ => 5);
        foreach (var bad in s.BlockedWords)
            if (Text.Fold(bad).Trim().Length > 1 && t.Contains(Text.Fold(bad).TrimEnd())) return new Verdict(0, [$"engelli kelime: {bad}"]);
        if (!string.IsNullOrWhiteSpace(body))
        {
            var b = Text.Fold(body);
            var hits = s.Wanted.Where(w => Text.Fold(w).Trim().Length > 3 && b.Contains(" " + Text.Fold(w).Trim())).Take(5).ToList();
            if (score > 0) score += Math.Min(15, hits.Count * 4);
            else if (hits.Count >= 2) { score = 30 + Math.Min(15, hits.Count * 3); reasons.AddRange(hits); }
        }
        return new Verdict(Math.Clamp(score, 0, 100), reasons);
    }

    // Turkish suffixes change word ends ("öğretmeni", "öğretmenler"): compare on the first letters.
    private static string StemOf(string word) => word.Length > 6 ? word[..(word.Length - 2)] : word;

    public static bool IsRemote(string text)
    {
        var f = Text.Fold(text);
        return f.Contains(" uzaktan ") || f.Contains(" remote ") || f.Contains(" evden calis");
    }

    /// <summary>Which of the configured places the text names (empty when none).</summary>
    public static string? NearPlace(string text, AvSettings s)
    {
        var f = Text.Fold(text);
        foreach (var p in s.Places)
        {
            var fp = Text.Fold(p);
            if (fp.Trim().Length > 2 && f.Contains(fp)) return p;
        }
        return null;
    }

    [GeneratedRegex(@"(?<!\p{L})(IT|BT)(?!\p{L})")] private static partial Regex UpperIt();
}
