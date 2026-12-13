using System.Globalization;
using System.Text.RegularExpressions;

namespace Rota.Core;

/// <summary>Finds earlier applications to the same company (and similar roles).</summary>
public static partial class Matching
{
    private static readonly string[] CompanyNoise =
        ["a.ş.", "aş", "a.s.", "ltd.", "ltd", "şti.", "şti", "san.", "tic.", "inc.", "inc", "llc", "gmbh", "corp.", "corp", "co.",
         "teknoloji", "teknolojileri", "technologies", "technology", "yazılım", "software", "bilişim", "holding", "group", "grup"];

    public static string NormalizeCompany(string name)
    {
        var s = name.ToLower(CultureInfo.GetCultureInfo("tr-TR")).Trim();
        var words = Ws().Split(s).Where(w => w.Length > 0 && !CompanyNoise.Contains(w)).ToArray();
        return string.Join(' ', words).Trim(' ', '.', ',', '-');
    }

    private static HashSet<string> RoleTokens(string role) =>
        Ws().Split(role.ToLower(CultureInfo.GetCultureInfo("tr-TR"))).Where(w => w.Length > 1).ToHashSet();

    public sealed record Duplicate(JobApplication Earlier, bool SameRole);

    /// <summary>Earlier applications to the same company, most recent first.</summary>
    public static List<Duplicate> Find(IEnumerable<JobApplication> all, string company, string role, Guid? exclude = null)
    {
        var key = NormalizeCompany(company);
        if (key.Length < 2) return [];
        var tokens = RoleTokens(role);
        return all.Where(a => a.Id != exclude && NormalizeCompany(a.Company) == key)
                  .OrderByDescending(a => a.AppliedOn ?? a.Created)
                  .Select(a =>
                  {
                      var other = RoleTokens(a.Role);
                      var union = tokens.Union(other).Count();
                      var same = union > 0 && tokens.Intersect(other).Count() / (double)union >= 0.5;
                      return new Duplicate(a, same);
                  }).ToList();
    }

    [GeneratedRegex(@"[\s,()/]+")] private static partial Regex Ws();
}
