using Rota.Core;

namespace Rota.Tests;

// All data here is made up (fictional companies), never real applications.
public class SmartTests
{
    private static readonly DateOnly Today = new(2026, 3, 20);

    [Fact]
    public void Parses_schema_org_job_posting()
    {
        const string html = """
            <html><head><title>ignored</title>
            <script type="application/ld+json">
            {"@context":"https://schema.org","@type":"JobPosting","title":"Backend Developer",
             "hiringOrganization":{"@type":"Organization","name":"Contoso"},
             "jobLocation":{"@type":"Place","address":{"addressLocality":"İstanbul"}},
             "validThrough":"2026-04-01T00:00","description":"<p>We use <b>C#</b>, Docker and PostgreSQL. Hybrid.</p>"}
            </script></head><body></body></html>
            """;
        var p = PostingParser.FromHtml(html, "https://www.linkedin.com/jobs/view/1");
        Assert.Equal("Backend Developer", p.Role);
        Assert.Equal("Contoso", p.Company);
        Assert.Equal("İstanbul", p.Location);
        Assert.Equal(new DateOnly(2026, 4, 1), p.Deadline);
        Assert.Equal(Source.LinkedIn, p.Source);
        Assert.Equal(WorkMode.Hybrid, p.WorkMode);
        Assert.Contains("C#", p.Skills);
        Assert.Contains("Docker", p.Skills);
        Assert.Contains("PostgreSQL", p.Skills);
    }

    [Fact]
    public void Falls_back_to_title_tag()
    {
        var p = PostingParser.FromHtml("<html><head><title>Contoso hiring .NET Engineer in Ankara | LinkedIn</title></head></html>", "https://linkedin.com/x");
        Assert.Equal("Contoso", p.Company);
        Assert.Equal(".NET Engineer", p.Role);
        Assert.Equal("Ankara", p.Location);
    }

    [Fact]
    public void Parses_pasted_text_with_turkish_fields_and_deadline()
    {
        var p = PostingParser.FromText("Pozisyon: Yazılım Geliştirici\nŞirket: Fabrikam\nUzaktan çalışma\nSon başvuru tarihi: 15.04.2026\nPython ve SQL bilgisi, iyi derecede İngilizce");
        Assert.Equal("Yazılım Geliştirici", p.Role);
        Assert.Equal("Fabrikam", p.Company);
        Assert.Equal(WorkMode.Remote, p.WorkMode);
        Assert.Equal(new DateOnly(2026, 4, 15), p.Deadline);
        Assert.Equal(["Python", "SQL", "English"], p.Skills);
    }

    [Fact]
    public void Skills_do_not_match_inside_other_words()
    {
        Assert.DoesNotContain("Go", Skills.Find("We are going to grow"));
        Assert.DoesNotContain("Java", Skills.Find("JavaScript only"));
        Assert.Contains("JavaScript", Skills.Find("JavaScript only"));
    }

    [Fact]
    public void Fit_reports_missing_skills()
    {
        var fit = Skills.Fit(["C#", "Docker", "SQL", "English"], "Experienced C# developer, strong SQL. İngilizce: ileri.")!;
        Assert.Equal(75, fit.Score);
        Assert.Equal(["Docker"], fit.Missing);
    }

    [Fact]
    public void Duplicate_ignores_legal_suffixes()
    {
        var earlier = new JobApplication { Company = "Contoso Teknoloji A.Ş.", Role = "Backend Developer", Stage = Stage.Rejected };
        var d = Matching.Find([earlier], "contoso", "Senior Backend Developer");
        Assert.Single(d);
        Assert.True(d[0].SameRole);
        Assert.Empty(Matching.Find([earlier], "Northwind", "Backend Developer"));
    }

    [Fact]
    public void Snooze_moves_the_due_date()
    {
        var a = new JobApplication { Stage = Stage.Applied, AppliedOn = Today.AddDays(-10) };
        FollowUp.Snooze(a, Today, 3);
        Assert.Equal(Today.AddDays(3), FollowUp.Next(a, Today)!.Due);
        FollowUp.Complete(a, NextKind.FollowUp, Today);
        Assert.Equal(1, a.FollowUps);
        Assert.Equal(Today.AddDays(FollowUp.ColdDays), FollowUp.Next(a, Today)!.Due);
    }

    [Fact]
    public void Learned_gap_follows_median_reply_time()
    {
        var apps = Enumerable.Range(0, 5).Select(i =>
        {
            var a = new JobApplication { AppliedOn = Today.AddDays(-30), Stage = Stage.Applied };
            a.MoveTo(Stage.Interview, Today.AddDays(-30 + 4));
            return a;
        }).ToList();
        Assert.Equal(6, Insights.LearnedGap(apps));
        Assert.Equal(FollowUp.ColdDays, Insights.LearnedGap(apps.Take(4)));
    }

    [Fact]
    public void Findings_need_enough_data()
    {
        var f = Insights.Findings([new JobApplication { AppliedOn = Today }], tr: false);
        Assert.Single(f);
        Assert.Contains("at least", f[0]);
    }

    [Fact]
    public void Email_rejection_is_matched_to_company()
    {
        var app = new JobApplication { Company = "Northwind Traders", Role = "Developer", Stage = Stage.Applied };
        const string eml = "From: Recruiting <jobs@northwindtraders.example>\r\nSubject: =?utf-8?Q?Ba=C5=9Fvurunuz_hk.?=\r\n\r\nMerhaba, maalesef bu aşamada başka bir adayla ilerlemeye karar verdik.";
        var v = EmailReader.Read(eml, [app]);
        Assert.Equal(EmailKind.Rejection, v.Kind);
        Assert.Same(app, v.Match);
        Assert.Equal("Başvurunuz hk.", v.Subject);
    }

    [Fact]
    public void Email_interview_invite_in_english()
    {
        var v = EmailReader.Read("From: a@fabrikam.example\nSubject: Next steps\n\nWe'd like to invite you to an interview. Please share your availability.", []);
        Assert.Equal(EmailKind.Interview, v.Kind);
        Assert.Null(v.Match);
    }

    [Fact]
    public void Store_round_trips_and_keeps_a_backup()
    {
        var dir = Path.Combine(Path.GetTempPath(), "rota-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new Store(dir);
            var data = new RotaData();
            data.Applications.Add(new JobApplication { Company = "Litware", Role = "QA", Stage = Stage.Applied, AppliedOn = Today });
            store.Save(data);
            var back = store.Load();
            Assert.Equal("Litware", back.Applications[0].Company);
            Assert.Equal(Stage.Applied, back.Applications[0].Stage);
            Assert.Single(Directory.GetFiles(Path.Combine(dir, "backups")));
            Assert.True(Directory.Exists(store.FolderFor(back.Applications[0])));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Legacy_import_maps_statuses_and_skips_known()
    {
        const string json = """[{"Company":"Adatum","Position":"Junior Developer","Link":"https://www.kariyer.net/is-ilani/x","Status":"Mülakat","AppliedDate":"2026-03-01","Deadline":"","Notes":"","Id":"3f2504e04f8941d39a0c0305e82c3301","Created":1772000000}]""";
        var first = LegacyImport.Read(json, []);
        Assert.Single(first);
        Assert.Equal(Stage.Interview, first[0].Stage);
        Assert.Equal(Source.KariyerNet, first[0].Source);
        Assert.Equal(new DateOnly(2026, 3, 1), first[0].AppliedOn);
        Assert.Empty(LegacyImport.Read(json, first));
    }

    [Fact]
    public void Templates_are_filled_in()
    {
        var a = new JobApplication { Company = "Proseware", Role = "WPF Developer", AppliedOn = Today, Skills = ["WPF", "C#"] };
        var tr = Templates.For(a, tr: true)[0];
        Assert.Contains("Proseware", tr.Body);
        Assert.Contains("WPF ve C#", tr.Body);
        Assert.Equal(0, Templates.IndexFor(NextKind.FollowUp));
    }

    [Fact]
    public void Interview_prep_uses_posting_skills()
    {
        var s = InterviewPrep.For(new JobApplication { Company = "Wingtip", Skills = ["Docker", "Figma"] }, tr: false);
        Assert.Contains(s[0].Items, q => q.StartsWith("Docker:"));
        Assert.Contains(s[0].Items, q => q.StartsWith("Figma:"));
    }

    [Fact]
    public void Fit_works_beyond_it_jobs()
    {
        const string posting = "Özel okulumuz için Tarih Öğretmeni arıyoruz. Pedagojik formasyon sahibi, sınıf yönetimi güçlü, LGS ve YKS sınav hazırlık deneyimi olan, müfredat planlaması yapabilen adaylar.";
        var teacher = Skills.FitText(posting, "Tarih bölümü mezunu. Pedagojik formasyon. 3 yıl tarih öğretmeni; YKS sınav hazırlık, sınıf yönetimi, ders planı.");
        var cook = Skills.FitText(posting, "Aşçı yardımcısı, mutfak hijyeni, HACCP, servis elemanı.");
        Assert.NotNull(teacher);
        Assert.True(teacher > 60, $"teacher {teacher}");
        Assert.True(teacher > (cook ?? 0) + 30, $"teacher {teacher} cook {cook}");
    }

    [Fact]
    public void A_dates_line_is_not_a_history_skill() =>
        Assert.DoesNotContain("History", Skills.Find("Başlangıç tarihi: 1 Şubat. Son başvuru tarihi 10 Ocak."));
}
