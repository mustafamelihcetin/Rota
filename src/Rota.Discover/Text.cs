using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Rota.Discover;

public static partial class Text
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>Lower case, Turkish letters folded to ASCII, punctuation to spaces, single spaced, padded with spaces.</summary>
    public static string Fold(string? s)
    {
        if (string.IsNullOrEmpty(s)) return " ";
        var sb = new StringBuilder(s.Length + 2).Append(' ');
        foreach (var ch in s.ToLower(Tr))
        {
            var c = ch switch
            {
                'ı' or 'i' or 'î' => 'i', 'ş' => 's', 'ğ' => 'g', 'ü' or 'û' => 'u', 'ö' => 'o', 'ç' => 'c', 'â' => 'a',
                '\u0307' => '\0', // combining dot left over from "İ".ToLower() in some cultures
                _ => ch,
            };
            if (c == '\0') continue;
            if (char.IsLetterOrDigit(c) || c is '+' or '#' or '.') sb.Append(c);
            else if (sb[^1] != ' ') sb.Append(' ');
        }
        if (sb[^1] != ' ') sb.Append(' ');
        // Keep dots only inside words (".net", "asp.net"), not at sentence ends.
        var r = sb.ToString();
        while (r.Contains(". ")) r = r.Replace(". ", " ");
        while (r.Contains("  ")) r = r.Replace("  ", " ");
        return r;
    }

    public static string Squash(string? s) => string.IsNullOrWhiteSpace(s) ? "" : Spaces().Replace(s, " ").Trim();

    public static string Cut(string s, int max) => s.Length <= max ? s : s[..max].TrimEnd() + "…";

    public static string Hash(string s) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(s)))[..16].ToLowerInvariant();

    /// <summary>A URL without fragment, tracking query, trailing slash and case differences in the host.</summary>
    public static string NormalizeUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return url.Trim();
        var keep = u.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !p.StartsWith("utm_", StringComparison.OrdinalIgnoreCase) && !p.StartsWith("refId=", StringComparison.OrdinalIgnoreCase)
                        && !p.StartsWith("trackingId=", StringComparison.OrdinalIgnoreCase) && !p.StartsWith("position=", StringComparison.OrdinalIgnoreCase)
                        && !p.StartsWith("pageNum=", StringComparison.OrdinalIgnoreCase));
        var q = string.Join("&", keep);
        var host = u.Host.ToLowerInvariant();
        if (host.StartsWith("www.")) host = host[4..];
        return $"{host}{u.AbsolutePath.TrimEnd('/')}{(q.Length > 0 ? "?" + q : "")}";
    }

    public static string Host(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) ? (u.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.Host[4..] : u.Host).ToLowerInvariant() : "";

    /// <summary>Registrable-ish domain: last two labels, or three for .com.tr style endings.</summary>
    public static string Domain(string url)
    {
        var parts = Host(url).Split('.');
        if (parts.Length <= 2) return string.Join('.', parts);
        var two = parts[^2];
        var n = two is "com" or "net" or "org" or "gov" or "edu" or "gen" or "biz" or "info" or "web" or "av" or "bel" or "k12" && parts[^1].Length == 2 ? 3 : 2;
        return string.Join('.', parts[^Math.Min(n, parts.Length)..]);
    }

    public static double DistanceKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371;
        double dLat = (lat2 - lat1) * Math.PI / 180, dLon = (lon2 - lon1) * Math.PI / 180;
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(lat1 * Math.PI / 180) * Math.Cos(lat2 * Math.PI / 180) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return R * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    public static IEnumerable<string> Emails(string text) =>
        EmailRx().Matches(text).Select(m => m.Value.TrimEnd('.').ToLowerInvariant()).Distinct();

    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}")] private static partial Regex EmailRx();
}
