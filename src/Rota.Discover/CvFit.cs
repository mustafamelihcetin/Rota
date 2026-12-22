namespace Rota.Discover;

/// <summary>How much of what a posting asks for appears in the CV (skills only, not prose). Null when the posting names too little.</summary>
public static class CvFit
{
    private static readonly string[] Skills =
    [
        "c#", ".net", "asp.net", "java", "python", "javascript", "typescript", "react", "angular", "vue", "node", "php", "html", "css",
        "sql", "mssql", "mysql", "postgresql", "oracle", "mongodb", "sap", "abap", "erp", "logo", "netsis", "mikro", "crm", "power bi", "excel",
        "network", "cisco", "fortigate", "firewall", "vpn", "active directory", "windows server", "linux", "vmware", "hyper-v", "azure", "aws",
        "docker", "kubernetes", "git", "devops", "ci/cd", "rest", "api", "flutter", "kotlin", "swift", "android", "ios", "unity", "wpf",
        "yazilim", "veritabani", "donanim", "helpdesk", "teknik destek", "siber", "yedekleme", "backup", "office 365", "microsoft 365",
        "plc", "scada", "mes", "otomasyon", "yapay zeka", "machine learning", "veri analizi", "etl", "test", "selenium", "jira", "agile", "scrum",
    ];

    public static List<string> Found(string text)
    {
        var f = Text.Fold(text);
        return Skills.Where(s => f.Contains(" " + Text.Fold(s).Trim() + " ") || (s.Contains('.') || s.Contains('#') || s.Contains('/') ? f.Contains(s) : false)).ToList();
    }

    public static int? Best(string posting, IReadOnlyList<string> cvs)
    {
        if (cvs.Count == 0) return null;
        var wanted = Found(posting);
        if (wanted.Count < 2) return null;
        return cvs.Select(cv => { var have = Found(cv).ToHashSet(); return (int)Math.Round(100.0 * wanted.Count(have.Contains) / wanted.Count); }).Max();
    }
}
