using System.Text.Json;

namespace Rota.Discover;

/// <summary>
/// Hiring systems with a public job feed (Greenhouse, Lever, Ashby, Workable, SmartRecruiters). Reading the feed is
/// sturdier than reading their pages, which are drawn by JavaScript and change often. Unknown systems fall back to the page.
/// </summary>
public static class AtsApi
{
    public sealed record Job(string Title, string Url, string Location, string Description);

    /// <summary>The feed address for a careers page on a known system, or null.</summary>
    public static string? FeedFor(string careersUrl)
    {
        if (!Uri.TryCreate(careersUrl, UriKind.Absolute, out var u)) return null;
        var host = u.Host.ToLowerInvariant();
        var co = u.AbsolutePath.Trim('/').Split('/').FirstOrDefault() ?? "";
        if (co.Length == 0) return null;
        return host switch
        {
            "boards.greenhouse.io" or "job-boards.greenhouse.io" => $"https://boards-api.greenhouse.io/v1/boards/{co}/jobs?content=true",
            "jobs.lever.co" => $"https://api.lever.co/v0/postings/{co}?mode=json",
            "jobs.ashbyhq.com" => $"https://api.ashbyhq.com/posting-api/job-board/{co}",
            "apply.workable.com" => $"https://apply.workable.com/api/v1/widget/accounts/{co}",
            "careers.smartrecruiters.com" or "jobs.smartrecruiters.com" => $"https://api.smartrecruiters.com/v1/companies/{co}/postings?limit=100",
            _ => null,
        };
    }

    public static List<Job> Parse(string feedUrl, string json)
    {
        var list = new List<Job>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            static string S(JsonElement e, params string[] path)
            {
                foreach (var p in path)
                {
                    if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out e)) return "";
                }
                return e.ValueKind == JsonValueKind.String ? e.GetString() ?? "" : "";
            }
            IEnumerable<JsonElement> Arr(JsonElement e, string? prop) =>
                prop is null ? (e.ValueKind == JsonValueKind.Array ? e.EnumerateArray() : [])
                : e.ValueKind == JsonValueKind.Object && e.TryGetProperty(prop, out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray() : [];

            if (feedUrl.Contains("greenhouse.io"))
                list.AddRange(Arr(root, "jobs").Select(j => new Job(S(j, "title"), S(j, "absolute_url"), S(j, "location", "name"), Html.Clean(S(j, "content")))));
            else if (feedUrl.Contains("lever.co"))
                list.AddRange(Arr(root, null).Select(j => new Job(S(j, "text"), S(j, "hostedUrl"), S(j, "categories", "location"), S(j, "descriptionPlain"))));
            else if (feedUrl.Contains("ashbyhq.com"))
                list.AddRange(Arr(root, "jobs").Select(j => new Job(S(j, "title"), S(j, "jobUrl"), S(j, "location"), S(j, "descriptionPlain"))));
            else if (feedUrl.Contains("workable.com"))
                list.AddRange(Arr(root, "jobs").Select(j => new Job(S(j, "title"), S(j, "url"), string.Join(", ", new[] { S(j, "city"), S(j, "country") }.Where(x => x.Length > 0)), "")));
            else if (feedUrl.Contains("smartrecruiters.com"))
            {
                var co = new Uri(feedUrl).AbsolutePath.Split('/')[3];
                list.AddRange(Arr(root, "content").Select(j => new Job(S(j, "name"), $"https://jobs.smartrecruiters.com/{co}/{S(j, "id")}",
                    string.Join(", ", new[] { S(j, "location", "city"), S(j, "location", "country") }.Where(x => x.Length > 0)), "")));
            }
        }
        catch (JsonException) { }
        return list.Where(j => j.Title.Length > 2 && j.Url.StartsWith("http")).ToList();
    }
}
