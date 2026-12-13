using System.Globalization;
using System.Text.Json;

namespace Rota.Core;

/// <summary>Imports applications from the earlier "Başvuru Takip" app (basvurular.json). Runs locally only.</summary>
public static class LegacyImport
{
    private sealed class Old
    {
        public string Company { get; set; } = "";
        public string Position { get; set; } = "";
        public string Link { get; set; } = "";
        public string Status { get; set; } = "";
        public string AppliedDate { get; set; } = "";
        public string Deadline { get; set; } = "";
        public string Notes { get; set; } = "";
        public string Id { get; set; } = "";
        public double Created { get; set; }
    }

    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BasvuruTakip", "basvurular.json");

    /// <summary>Converts the old file; skips entries already imported (same old id).</summary>
    public static List<JobApplication> Read(string json, IEnumerable<JobApplication> existing)
    {
        var old = JsonSerializer.Deserialize<List<Old>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        var known = existing.Select(e => e.Id).ToHashSet();
        var list = new List<JobApplication>();
        foreach (var o in old)
        {
            var id = Guid.TryParse(o.Id, out var g) ? g : Guid.NewGuid();
            if (known.Contains(id)) continue;
            var created = o.Created > 0 ? DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds((long)o.Created).LocalDateTime) : DateOnly.FromDateTime(DateTime.Today);
            var a = new JobApplication
            {
                Id = id, Company = o.Company.Trim(), Role = o.Position.Trim(), Url = o.Link.Trim(), Notes = o.Notes,
                Source = PostingParser.SourceFromUrl(o.Link), Created = created,
                AppliedOn = Date(o.AppliedDate), Deadline = Date(o.Deadline),
                Stage = o.Status switch
                {
                    "Başvuruldu" => Stage.Applied, "Mülakat" => Stage.Interview, "Teklif" => Stage.Offer,
                    "Olumsuz" => Stage.Rejected, "Arşiv" => Stage.Withdrawn, _ => Stage.Saved,
                },
            };
            if (a.Stage != Stage.Saved) a.AppliedOn ??= created;
            a.History.Add(new StageChange { On = a.AppliedOn ?? created, Stage = a.Stage });
            a.Skills = Skills.Find(a.Role + "\n" + a.Notes);
            list.Add(a);
        }
        return list;
    }

    private static DateOnly? Date(string s)
    {
        string[] f = ["yyyy-MM-dd", "dd.MM.yyyy", "d.M.yyyy", "dd/MM/yyyy", "d/M/yyyy"];
        return DateOnly.TryParseExact(s.Trim(), f, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }
}
