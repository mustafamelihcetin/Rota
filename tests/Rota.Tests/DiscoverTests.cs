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
}
