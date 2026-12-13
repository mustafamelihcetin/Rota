namespace Rota.Core;

/// <summary>Numbers that tell the user what is working, computed from their own history.</summary>
public static class Insights
{
    public const int MinSamples = 5;

    private static bool Reached(JobApplication a, Stage s) => a.Stage == s || a.History.Any(h => h.Stage == s)
        || (s == Stage.Interview && a.Stage == Stage.Offer);

    private static bool Responded(JobApplication a) =>
        Reached(a, Stage.Interview) || Reached(a, Stage.Offer) || Reached(a, Stage.Rejected);

    private static bool Sent(JobApplication a) => a.AppliedOn is not null;

    /// <summary>Days from applying to the first reply (interview, offer or rejection).</summary>
    public static List<int> ReplyDays(IEnumerable<JobApplication> apps) =>
        apps.Where(a => a.AppliedOn is not null)
            .Select(a => (a.AppliedOn!.Value, First: a.History.Where(h => h.Stage is Stage.Interview or Stage.Offer or Stage.Rejected)
                                                       .OrderBy(h => h.On).FirstOrDefault()))
            .Where(x => x.First is not null && x.First.On >= x.Value)
            .Select(x => x.First!.On.DayNumber - x.Value.DayNumber).ToList();

    public static int? Median(List<int> xs)
    {
        if (xs.Count == 0) return null;
        var s = xs.Order().ToList();
        return s.Count % 2 == 1 ? s[s.Count / 2] : (int)Math.Round((s[s.Count / 2 - 1] + s[s.Count / 2]) / 2.0);
    }

    /// <summary>Follow-up gap for cold applications: the user's median reply time + 2 days, within 5–14, once there is enough data.</summary>
    public static int LearnedGap(IEnumerable<JobApplication> apps)
    {
        var days = ReplyDays(apps);
        return days.Count < MinSamples ? FollowUp.ColdDays : Math.Clamp(Median(days)!.Value + 2, 5, 14);
    }

    public sealed record Funnel(int Saved, int Applied, int Responded, int Interview, int Offer);

    public static Funnel FunnelOf(IReadOnlyCollection<JobApplication> apps) => new(
        apps.Count, apps.Count(Sent), apps.Count(a => Sent(a) && Responded(a)),
        apps.Count(a => Reached(a, Stage.Interview)), apps.Count(a => Reached(a, Stage.Offer)));

    public sealed record Rate(string Key, int Sent, int Responded, int Interviews)
    {
        public double ResponseRate => Sent == 0 ? 0 : (double)Responded / Sent;
    }

    public static List<Rate> RatesBy(IEnumerable<JobApplication> apps, Func<JobApplication, string> key) =>
        apps.Where(Sent).GroupBy(key).Where(g => g.Key.Length > 0)
            .Select(g => new Rate(g.Key, g.Count(), g.Count(Responded), g.Count(a => Reached(a, Stage.Interview))))
            .OrderByDescending(r => r.ResponseRate).ThenByDescending(r => r.Sent).ToList();

    /// <summary>Applications sent per week, oldest first, for the last <paramref name="weeks"/> weeks (weeks start Monday).</summary>
    public static int[] Weekly(IEnumerable<JobApplication> apps, DateOnly today, int weeks = 8)
    {
        var monday = WeekStart(today);
        var counts = new int[weeks];
        foreach (var a in apps.Where(Sent))
        {
            var w = (monday.DayNumber - WeekStart(a.AppliedOn!.Value).DayNumber) / 7;
            if (w is >= 0 && w < weeks) counts[weeks - 1 - w]++;
        }
        return counts;
    }

    public static DateOnly WeekStart(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    /// <summary>Plain-language findings; only claims backed by at least <see cref="MinSamples"/> applications.</summary>
    public static List<string> Findings(IReadOnlyCollection<JobApplication> apps, bool tr)
    {
        var list = new List<string>();
        var sent = apps.Where(Sent).ToList();
        if (sent.Count < MinSamples)
        {
            list.Add(tr ? $"İçgörüler için en az {MinSamples} gönderilmiş başvuru gerekiyor (şu an {sent.Count})."
                        : $"Insights need at least {MinSamples} sent applications (now {sent.Count}).");
            return list;
        }

        var overall = sent.Count(Responded) / (double)sent.Count;
        var bySource = RatesBy(sent, a => a.Source.ToString()).Where(r => r.Sent >= 3).ToList();
        if (bySource.Count >= 2 && bySource[0].ResponseRate > 0 && bySource[0].ResponseRate >= overall * 1.5)
        {
            var best = bySource[0];
            var x = overall > 0 ? best.ResponseRate / overall : 0;
            list.Add(tr ? $"{SourceName(best.Key, tr)} başvuruların ortalamanın {x:0.#} katı yanıt alıyor. Oraya ağırlık ver."
                        : $"{SourceName(best.Key, tr)} applications get {x:0.#}× the average reply rate. Lean into it.");
        }

        var byCv = RatesBy(sent, a => a.CvVersion).Where(r => r.Sent >= 3).ToList();
        if (byCv.Count >= 2 && byCv[0].ResponseRate > byCv[^1].ResponseRate)
            list.Add(tr ? $"\"{byCv[0].Key}\" CV'n %{byCv[0].ResponseRate * 100:0} yanıt alıyor, \"{byCv[^1].Key}\" ise %{byCv[^1].ResponseRate * 100:0}."
                        : $"Your \"{byCv[0].Key}\" CV gets {byCv[0].ResponseRate * 100:0}% replies vs {byCv[^1].ResponseRate * 100:0}% for \"{byCv[^1].Key}\".");

        var rejected = apps.Where(a => a.Stage == Stage.Rejected).ToList();
        if (rejected.Count >= 3)
        {
            var afterInterview = rejected.Count(a => a.History.Any(h => h.Stage == Stage.Interview));
            list.Add(afterInterview * 2 > rejected.Count
                ? (tr ? "Retlerin çoğu görüşmeden sonra geliyor: CV'n kapıyı açıyor, görüşme hazırlığına odaklan."
                      : "Most rejections come after interviews: your CV opens doors — focus on interview prep.")
                : (tr ? "Retlerin çoğu görüşmeden önce geliyor: CV'yi ilana göre uyarlamak en hızlı kazanç."
                      : "Most rejections come before any interview: tailoring the CV to each posting is the quickest win."));
        }

        var fits = sent.Where(a => a.Fit is not null).ToList();
        var hi = fits.Where(a => a.Fit >= 70).ToList(); var lo = fits.Where(a => a.Fit < 70).ToList();
        if (hi.Count >= 3 && lo.Count >= 3)
        {
            double R(List<JobApplication> g) => g.Count(Responded) / (double)g.Count;
            if (R(hi) > R(lo))
                list.Add(tr ? $"Uyumu %70 üstü ilanlarda yanıt oranın %{R(hi) * 100:0}, altındakilerde %{R(lo) * 100:0}. Az ama isabetli başvur."
                            : $"Postings with 70%+ fit reply {R(hi) * 100:0}% of the time vs {R(lo) * 100:0}% below. Fewer, better-aimed applications win.");
        }

        var med = Median(ReplyDays(apps));
        if (med is { } m && ReplyDays(apps).Count >= MinSamples)
            list.Add(tr ? $"Şirketler sana ortalama {m} günde dönüyor; takip hatırlatmaları buna göre ayarlandı."
                        : $"Companies reply in about {m} days for you; follow-up reminders are tuned to that.");

        if (list.Count == 0)
            list.Add(tr ? "Henüz belirgin bir örüntü yok. Başvurdukça burası netleşecek." : "No clear pattern yet. It sharpens as you apply.");
        return list;
    }

    public static string SourceName(string key, bool tr) => key switch
    {
        nameof(Source.LinkedIn) => "LinkedIn", nameof(Source.KariyerNet) => "Kariyer.net",
        nameof(Source.Referral) => tr ? "Referanslı" : "Referral", nameof(Source.CompanySite) => tr ? "Şirket sitesi" : "Company-site",
        _ => tr ? "Diğer" : "Other",
    };
}
