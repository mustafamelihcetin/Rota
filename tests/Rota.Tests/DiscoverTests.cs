using System.IO;
using Rota.Discover;

namespace Rota.Tests;

public class DiscoverTests
{
    [Theory]
    [InlineData("Bilgi İşlem Uzmanı", true)]
    [InlineData("Yazılım Geliştirici", true)]
    [InlineData("IT Destek Sorumlusu", true)]
    [InlineData("EĞİTİM Koordinatörü", false)]
    [InlineData("International Sales Manager", false)]
    [InlineData("Muhasebe Uzmanı", false)]
    public void Scores_it_titles_without_false_friends(string title, bool it) =>
        Assert.Equal(it, Classifier.Score(title).Score >= 40);

    [Fact]
    public void Drops_postings_only_for_disabled_applicants() =>
        Assert.True(Classifier.IsForDisabled("Engelli Bilgi İşlem Personeli"));

    [Fact]
    public void Reads_jobposting_with_company_logo()
    {
        var doc = Html.Parse("""
            <html><head><script type="application/ld+json">
            {"@context":"https://schema.org","@type":"JobPosting","title":"Yazılım Uzmanı",
             "hiringOrganization":{"@type":"Organization","name":"Örnek A.Ş.","logo":{"@type":"ImageObject","url":"https://ornek.com/logo.png"}},
             "jobLocation":{"address":{"addressLocality":"Merkez","addressRegion":"Örnekil"}},"description":"Açıklama"}
            </script></head><body></body></html>
            """);
        var p = Assert.Single(Html.JobPostings(doc, "https://ornek.com/ilan/1"));
        Assert.Equal("Örnek A.Ş.", p.Company);
        Assert.Equal("https://ornek.com/logo.png", p.Logo);
        Assert.Contains("Merkez", p.Location);
    }

    [Fact]
    public void Ignores_relative_or_missing_logo()
    {
        var doc = Html.Parse("""<script type="application/ld+json">{"@type":"JobPosting","title":"IT Uzmanı","hiringOrganization":{"name":"X","logo":"/l.png"}}</script>""");
        Assert.Equal("", Assert.Single(Html.JobPostings(doc, "https://x.com")).Logo);
    }

    [Fact]
    public void Defaults_carry_no_place()
    {
        var s = new AvSettings();
        Assert.Equal("", s.Province);
        Assert.Equal("", s.DirectoryUrl);
        Assert.Empty(s.ZoneLists);
        Assert.Empty(s.Places);
        Assert.False(s.SetupDone);
    }

    [Fact]
    public void Imports_earlier_finder_data_once()
    {
        var dir = Directory.CreateTempSubdirectory("rota-discover-").FullName;
        try
        {
            var legacy = Path.Combine(dir, "legacy.json");
            File.WriteAllText(legacy, """{"Leads":[{"Id":"a","Title":"IT Uzmanı","State":"Saved"}],"TsoNextId":42,"TsoMaxId":99,"Settings":{"Province":"Örnekil"}}""");
            var store = new DiscoverStore(Path.Combine(dir, "data"));
            Assert.True(store.ImportLegacy(legacy));
            var d = store.Load();
            Assert.Equal(42, d.DirectoryNextId);
            Assert.Equal(99, d.DirectoryMaxId);
            Assert.True(d.Settings.SetupDone);
            Assert.Equal(LeadState.Saved, Assert.Single(d.Leads).State);
            Assert.False(store.ImportLegacy(legacy)); // never overwrites
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Cv_fit_rewards_shared_skills()
    {
        var hi = CvFit.Best("C# .NET SQL Server developer", ["Deneyim: C#, .NET, SQL Server, Azure"]);
        var lo = CvFit.Best("C# .NET SQL Server developer", ["Deneyim: Photoshop, Illustrator"]);
        Assert.True((hi ?? 0) > (lo ?? 0));
    }

    [Theory]
    [InlineData(404, "", true)]
    [InlineData(200, "<p>Bu ilan yayından kaldırılmıştır.</p>", true)]
    [InlineData(200, "<p>İlanın süresi dolmuştur</p>", true)]
    [InlineData(200, "<h1>Yazılım Uzmanı</h1><p>Başvur</p>", false)]
    [InlineData(403, "", false)]
    [InlineData(0, "", false)]
    public void Tells_a_removed_posting(int status, string html, bool gone) =>
        Assert.Equal(gone, Liveness.IsGone(new Page("https://x.com/ilan/1", status, html, "")));

    private static Lead L(string company, string title) => new() { Company = company, Title = title, Url = "https://x/" + title.GetHashCode() };

    [Theory]
    [InlineData("Örnek Kablo A.Ş.", "Bilgi İşlem Uzmanı", "Örnek Kablo San. ve Tic.", "Bilgi İşlem Uzmanı (Merkez)", true)]
    [InlineData("Örnek Kablo A.Ş.", "Acil Bilgi İşlem Uzmanı Aranıyor", "Örnek Kablo", "Bilgi İşlem Uzmanı", true)]
    [InlineData("Örnek Kablo A.Ş.", "Bilgi İşlem Uzmanı", "Örnek Kablo A.Ş.", "Bilgi İşlem Sorumlusu", false)]
    [InlineData("Örnek Kablo A.Ş.", "Bilgi İşlem Uzmanı", "Başka Tekstil A.Ş.", "Bilgi İşlem Uzmanı", false)]
    public void Tells_the_same_job_under_another_link(string c1, string t1, string c2, string t2, bool same) =>
        Assert.Equal(same, Scanner.SameJob(L(c1, t1), L(c2, t2)));

    [Fact]
    public void Repost_keeps_the_users_mark_and_every_link()
    {
        var data = new AvData();
        var hidden = L("Örnek Kablo", "IT Uzmanı"); hidden.State = LeadState.Dismissed; hidden.FirstSeen = DateTime.Now.AddDays(-5);
        var again = L("Örnek Kablo A.Ş.", "IT Uzmanı (Merkez)"); again.FirstSeen = DateTime.Now;
        data.Leads.AddRange([hidden, again]);
        Scanner.Revalidate(data);
        var kept = Assert.Single(data.Leads, l => l.Title.StartsWith("IT"));
        Assert.Equal(LeadState.Dismissed, kept.State);
        Assert.Contains(again.Url, kept.OtherUrls);
    }

    [Fact]
    public void Reads_public_hiring_system_feeds()
    {
        Assert.Equal("https://api.lever.co/v0/postings/ornek?mode=json", AtsApi.FeedFor("https://jobs.lever.co/ornek"));
        Assert.Null(AtsApi.FeedFor("https://ornek.com/kariyer"));
        var jobs = AtsApi.Parse("https://boards-api.greenhouse.io/v1/boards/ornek/jobs",
            """{"jobs":[{"title":"IT Specialist","absolute_url":"https://boards.greenhouse.io/ornek/jobs/1","location":{"name":"Istanbul"},"content":"&lt;p&gt;Windows&lt;/p&gt;"}]}""");
        var j = Assert.Single(jobs);
        Assert.Equal("Istanbul", j.Location);
        Assert.Equal("https://boards.greenhouse.io/ornek/jobs/1", j.Url);
    }

    [Fact]
    public void Every_province_has_its_districts_built_in()
    {
        foreach (var (name, _) in Regions.Provinces)
        {
            var l = Regions.BuiltIn(name);
            Assert.True(l.Count >= 3, name);
            Assert.Equal(name, l[0].Name);
            Assert.All(l, d => Assert.InRange(d.Lat, 35.5, 42.5));
        }
        Assert.Contains(Regions.BuiltIn("Tekirdağ"), d => d.Name == "Muratlı");
    }

    [Fact]
    public void Page_sentences_and_job_boards_are_not_company_jobs()
    {
        Assert.False(Careers.LooksLikeJobTitle("Bankamız bilgi teknolojileri uygulama geliştirme ekiplerindeki ilanları inceleyin"));
        Assert.True(Careers.LooksLikeJobTitle("Yazılım Uzmanı"));
        Assert.True(Careers.LooksLikeJobTitle("Bilgi İşlem Sorumlusu"));
        Assert.True(Careers.IsBoardOrSocial("https://www.linkedin.com/company/acme/jobs/"));
        Assert.False(Careers.LooksLikeJobTitle("Yapay zekâ kullanımında şeffaflık, sorumluluk ve etik ilkelere uygunluğu esas alırız."));
        Assert.False(Careers.LooksLikeJobTitle("Ekmek miksleri, ekmek geliştiriciler, ekşi hamurlar, donuk teknoloji"));
        Assert.False(Careers.LooksLikeJobTitle("Bilgi İşlem Danışmanlık"));
        Assert.True(Careers.LooksLikeJobTitle("Bilgi İşlem Danışmanı"));
        Assert.True(Careers.IsServicePage("https://www.acme.com.tr/tr/hizmetlerimiz/bilgi-islem-danismanlik/"));
        Assert.False(Careers.IsServicePage("https://www.vakifbank.com.tr/tr/bankamiz/hakkimizda/insan-kaynaklari/kariyer"));
        Assert.True(Careers.IsBoardOrSocial("https://www.brandbucket.com/careers"));
        Assert.True(Careers.NamesAbroad("Assistant Manager https://careers.unilever.com/en/job/bengaluru/assistant-manager/1"));
        Assert.False(Careers.NamesAbroad("Bilgi İşlem Uzmanı https://cv.inoportal.com/optimed/IlanDetay/539/1"));
    }

    [Fact]
    public void A_guess_without_posting_signs_is_marked_unsure_and_learnt_pages_are_skipped()
    {
        var s = new AvSettings();
        var emp = new Employer { Id = "x", Name = "Acme", Website = "https://acme.com.tr/" };
        var plain = Html.Parse("<html><body><h3>Bilgi İşlem Sorumlusu</h3><p>Firmamız 1990'dan beri hizmet veriyor.</p></body></html>");
        var lead = Assert.Single(Careers.Extract(plain, "https://acme.com.tr/", emp, s));
        Assert.True(lead.Unsure);

        var posting = Html.Parse("<html><body><h3>Bilgi İşlem Sorumlusu</h3><p>Aranan nitelikler: üniversite mezunu. Başvuru için formu doldurun.</p></body></html>");
        Assert.False(Assert.Single(Careers.Extract(posting, "https://acme.com.tr/", emp, s)).Unsure);
        Assert.False(Assert.Single(Careers.Extract(plain, "https://acme.com.tr/kariyer", emp, s)).Unsure);

        Careers.QuietPages = [Text.NormalizeUrl("https://acme.com.tr/")];
        try
        {
            Assert.Empty(Careers.Extract(plain, "https://acme.com.tr/", emp, s));
            Assert.Single(Careers.Extract(posting, "https://acme.com.tr/", emp, s)); // clear postings still come
        }
        finally { Careers.QuietPages = []; }
    }
}