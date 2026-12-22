using System.Text.Json;
using Rota.Core;
using Xunit;

namespace Rota.Tests;

public class SuggestionsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "rota-suggest-" + Guid.NewGuid().ToString("N"));
    private static readonly DateOnly Today = new(2026, 12, 22);

    public SuggestionsTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    private static string J(object o) => JsonSerializer.Serialize(o);

    [Fact]
    public void Inbox_adds_saved_applications_once_and_sets_bad_files_aside()
    {
        Suggestions.Announce(_dir);
        Assert.True(File.Exists(Path.Combine(Suggestions.InboxDir(_dir), ".supported")));
        File.WriteAllText(Path.Combine(Suggestions.InboxDir(_dir), "a.json"), J(new { Company = "Example Co", Role = "IT Specialist", Url = "https://example.com/jobs/1", Source = "kariyer.net" }));
        File.WriteAllText(Path.Combine(Suggestions.InboxDir(_dir), "b.json"), J(new { Company = "Example Co", Role = "IT Specialist", Url = "https://www.example.com/jobs/1/" }));
        File.WriteAllText(Path.Combine(Suggestions.InboxDir(_dir), "c.json"), "{ broken");
        var data = new RotaData();

        Assert.Equal(1, Suggestions.ImportInbox(_dir, data, Today));
        var a = Assert.Single(data.Applications);
        Assert.Equal(Stage.Saved, a.Stage);
        Assert.Equal(Source.KariyerNet, a.Source);
        Assert.Single(a.History);
        Assert.Empty(Directory.GetFiles(Suggestions.InboxDir(_dir), "*.json"));
        Assert.Single(Directory.GetFiles(Suggestions.InboxDir(_dir), "*.bad"));
    }

    [Fact]
    public void Provider_feed_hides_decided_and_known_jobs_and_keeps_decisions()
    {
        var dir = Path.Combine(Suggestions.ProvidersDir(_dir), "sample");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "provider.json"), J(new { Name = "Sample finder" }));
        File.WriteAllText(Path.Combine(dir, "feed.json"), J(new
        {
            Updated = DateTime.Now,
            Items = new[]
            {
                new { Id = "1", Company = "A", Role = "Developer", Url = "https://a.com/1" },
                new { Id = "2", Company = "B", Role = "Developer", Url = "https://b.com/2" },
                new { Id = "3", Company = "C", Role = "Developer", Url = "https://c.com/3" },
            },
        }));
        var p = Assert.Single(Suggestions.LoadProviders(_dir));
        Assert.Equal("Sample finder", p.Name);
        var apps = new List<JobApplication> { new() { Url = "https://www.c.com/3" } };
        Assert.Equal(2, p.Open(apps).Count());

        p.Dismissed.Add("1");
        Suggestions.SaveDecisions(p);
        var again = Assert.Single(Suggestions.LoadProviders(_dir));
        Assert.Equal(["2"], again.Open(apps).Select(s => s.Id));
    }

    [Fact]
    public void No_files_no_providers() => Assert.Empty(Suggestions.LoadProviders(_dir));
}
