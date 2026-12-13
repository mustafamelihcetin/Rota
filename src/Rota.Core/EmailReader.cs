using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Rota.Core;

public enum EmailKind { Unknown, Interview, Rejection, Offer, Received }

public sealed record EmailVerdict(EmailKind Kind, JobApplication? Match, string Subject, string From);

/// <summary>
/// Reads a dropped .eml file locally and guesses what it means (interview invite, rejection, offer, receipt)
/// and which application it belongs to. Nothing leaves the machine; the user confirms the change.
/// </summary>
public static partial class EmailReader
{
    private static readonly string[] Offer = ["teklif mektubu", "iş teklifi", "size teklif", "offer letter", "pleased to offer", "job offer", "offer of employment"];
    private static readonly string[] Rejection =
        ["olumsuz", "değerlendirmeye alamıyoruz", "başka bir adayla", "başka adaylarla", "sürece devam etmeme", "maalesef",
         "unfortunately", "not to move forward", "not moving forward", "other candidates", "decided to pursue", "regret to inform", "will not be progressing"];
    private static readonly string[] Interview =
        ["mülakat", "görüşme daveti", "görüşmeye davet", "görüşme planla", "uygun olduğunuz", "teknik görüşme",
         "interview", "schedule a call", "availability", "invite you to", "next round", "phone screen", "calendly"];
    private static readonly string[] Received = ["başvurunuz alındı", "başvurunuzu aldık", "application received", "thank you for applying", "we received your application"];

    public static EmailVerdict Read(string eml, IEnumerable<JobApplication> apps)
    {
        var (headers, body) = Split(eml);
        var subject = Header(headers, "Subject");
        var from = Header(headers, "From");
        var text = (subject + "\n" + PostingParser.PlainText(body)).ToLower(CultureInfo.GetCultureInfo("tr-TR"));

        var kind = Offer.Any(text.Contains) ? EmailKind.Offer
                 : Rejection.Any(text.Contains) ? EmailKind.Rejection
                 : Interview.Any(text.Contains) ? EmailKind.Interview
                 : Received.Any(text.Contains) ? EmailKind.Received
                 : EmailKind.Unknown;

        var domain = DomainRx().Match(from) is { Success: true } dm ? dm.Groups[1].Value.ToLowerInvariant() : "";
        var match = apps.Where(a => a.Company.Length > 1)
            .Select(a => (App: a, Key: Matching.NormalizeCompany(a.Company)))
            .Where(x => x.Key.Length > 1)
            .Select(x => (x.App, Score: (text.Contains(x.Key) ? 2 : 0) + (domain.Replace("-", "").Contains(x.Key.Replace(" ", "")) ? 3 : 0)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).ThenByDescending(x => JobApplication.IsOpen(x.App.Stage))
            .Select(x => x.App).FirstOrDefault();

        return new EmailVerdict(kind, match, subject, from);
    }

    public static Stage? StageFor(EmailKind k) => k switch
    {
        EmailKind.Interview => Stage.Interview, EmailKind.Rejection => Stage.Rejected, EmailKind.Offer => Stage.Offer, _ => null,
    };

    private static (string Headers, string Body) Split(string eml)
    {
        var i = eml.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        var j = eml.IndexOf("\n\n", StringComparison.Ordinal);
        var cut = i >= 0 && (j < 0 || i < j) ? i : j;
        if (cut < 0) return ("", eml);
        var body = eml[cut..];
        // Quoted-printable soft breaks and =XX escapes (UTF-8), enough for keyword matching.
        body = body.Replace("=\r\n", "").Replace("=\n", "");
        body = QpRx().Replace(body, m => "\u0001" + m.Groups[1].Value);
        body = DecodeQp(body);
        return (eml[..cut], body);
    }

    private static string DecodeQp(string s)
    {
        if (!s.Contains('\u0001')) return s;
        var bytes = new List<byte>(); var sb = new StringBuilder();
        for (var k = 0; k < s.Length; k++)
        {
            if (s[k] == '\u0001' && k + 2 < s.Length) { bytes.Add(Convert.ToByte(s.Substring(k + 1, 2), 16)); k += 2; continue; }
            if (bytes.Count > 0) { sb.Append(Encoding.UTF8.GetString([.. bytes])); bytes.Clear(); }
            sb.Append(s[k]);
        }
        if (bytes.Count > 0) sb.Append(Encoding.UTF8.GetString([.. bytes]));
        return sb.ToString();
    }

    private static string Header(string headers, string name)
    {
        var m = Regex.Match(headers, $@"^{name}:\s*(.*(?:\r?\n[ \t].*)*)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        return m.Success ? DecodeWord(Regex.Replace(m.Groups[1].Value, @"\r?\n[ \t]+", " ").Trim()) : "";
    }

    // =?utf-8?B?...?= and =?utf-8?Q?...?= encoded words.
    private static string DecodeWord(string v) => EncodedWord().Replace(v, m =>
    {
        try
        {
            var enc = Encoding.GetEncoding(m.Groups[1].Value);
            return m.Groups[2].Value.Equals("B", StringComparison.OrdinalIgnoreCase)
                ? enc.GetString(Convert.FromBase64String(m.Groups[3].Value))
                : DecodeQp(QpRx().Replace(m.Groups[3].Value.Replace('_', ' '), x => "\u0001" + x.Groups[1].Value));
        }
        catch (Exception e) when (e is ArgumentException or FormatException) { return m.Value; }
    });

    [GeneratedRegex(@"=([0-9A-Fa-f]{2})")] private static partial Regex QpRx();
    [GeneratedRegex(@"=\?([^?]+)\?([BbQq])\?([^?]*)\?=")] private static partial Regex EncodedWord();
    [GeneratedRegex(@"@([A-Za-z0-9.\-]+)")] private static partial Regex DomainRx();
}
