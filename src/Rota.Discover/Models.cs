namespace Rota.Discover;

public enum EmployerKind { Factory, Hospital, University, Office, Other }

public enum LeadState { New, Seen, Saved, Dismissed, SentToRota }

/// <summary>A workplace found near the home location (from OpenStreetMap, a job board or added by hand).</summary>
public sealed class Employer
{
    public string Id { get; set; } = "";              // "osm:node/123", "web:ornek.com.tr" or "manual:..."
    public string Name { get; set; } = "";
    public EmployerKind Kind { get; set; }
    public double Lat { get; set; }
    public double Lon { get; set; }
    public double DistanceKm { get; set; }
    public string Website { get; set; } = "";
    public string WebsiteFrom { get; set; } = "";     // OSM, Arama, Elle
    public DateTime? WebsiteSearched { get; set; }
    public List<string> CareerUrls { get; set; } = [];
    public DateTime? CareersFound { get; set; }       // when the home page was last searched for career links
    public DateTime? LastScanned { get; set; }
    public string LastError { get; set; } = "";
    public int Failures { get; set; }
    public bool AcceptsOpenApplication { get; set; }
    public string HrEmail { get; set; } = "";
    public int ItJobs { get; set; }
    public bool Ignored { get; set; }
    public DateTime Added { get; set; }
}

/// <summary>One job posting that looked like an IT job.</summary>
public sealed class Lead
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Company { get; set; } = "";
    public string Url { get; set; } = "";
    public string Source { get; set; } = "";
    public string Location { get; set; } = "";
    public bool Remote { get; set; }
    public bool LocationUnclear { get; set; }
    public string Snippet { get; set; } = "";
    public string Logo { get; set; } = "";
    public List<string> OtherUrls { get; set; } = []; // the same job on other sites (kept when copies are merged)            // the company's logo link, when the posting gives one
    public DateOnly? Posted { get; set; }
    public DateTime FirstSeen { get; set; }
    public DateTime LastSeen { get; set; }
    public int Score { get; set; }
    public List<string> Reasons { get; set; } = [];
    public string AiNote { get; set; } = "";
    public bool? AiSaysIt { get; set; }
    public LeadState State { get; set; }
    public string EmployerId { get; set; } = "";
    /// <summary>How much of the posting's skills are in the user's Rota CV (0–100), when known.</summary>
    public int? Fit { get; set; }
    /// <summary>Stage in Rota when the job is already there (Saved, Applied, …).</summary>
    public string RotaStage { get; set; } = "";
    /// <summary>A title read off a company page with no sign of a posting (no "Başvur", no requirements, not a career page): may not be a job.</summary>
    public bool Unsure { get; set; }
    /// <summary>The company page the title was read from, so hiding its non-jobs teaches the scan to skip that page's guesses.</summary>
    public string Page { get; set; } = "";
}

public sealed class SourceStatus
{
    public string Name { get; set; } = "";
    public DateTime? LastRun { get; set; }
    public bool Ok { get; set; }
    public int Found { get; set; }
    public string Note { get; set; } = "";
    public int FailStreak { get; set; }
}

public sealed class AvSettings
{
    public string Province { get; set; } = "";
    public int Plate { get; set; }
    public string HomeName { get; set; } = "";
    /// <summary>False until the first-run setup chose a region and a field (existing data counts as set up).</summary>
    public bool SetupDone { get; set; }
    /// <summary>Member-list pages (industrial zones, associations) read weekly for new workplaces.</summary>
    public List<string> ZoneLists { get; set; } = [];
    /// <summary>A numbered company directory (e.g. a chamber of commerce), "…firma_id={id}"; newest numbers = newest firms.</summary>
    public string DirectoryUrl { get; set; } = "";
    public string DirectoryName { get; set; } = "";

    /// <summary>"bt" = the built-in IT rules; "custom" = the phrases in Wanted.</summary>
    public string Field { get; set; } = "bt";
    /// <summary>Jobs the user wants (custom field): each phrase is a strong match in a title.</summary>
    public List<string> Wanted { get; set; } = [];
    /// <summary>Kinds of places to add from the map besides workplaces (school, library, museum …).</summary>
    public List<string> MapExtras { get; set; } = [];
    public bool IsIt => Field != "custom";
    public double HomeLat { get; set; }
    public double HomeLon { get; set; }
    public int RadiusKm { get; set; } = 45;

    /// <summary>Place names that count as "near" when a posting gives a location.</summary>
    public List<string> Places { get; set; } = [];

    /// <summary>Search words used on job boards.</summary>
    public List<string> BoardKeywords { get; set; } =
        ["bilgi işlem", "yazılım", "bilgisayar mühendisi", "bilişim", "IT", "sistem yöneticisi", "ERP"];

    /// <summary>Extra words of the user's own; each counts as a strong IT signal.</summary>
    public List<string> ExtraKeywords { get; set; } = [];
    public List<string> BlockedWords { get; set; } = [];

    public int MinScore { get; set; } = 40;
    public bool ShowRemote { get; set; } = true;
    public bool UseClaude { get; set; }
    public string ClaudeKeyProtected { get; set; } = "";
    public string ClaudeModel { get; set; } = "claude-opus-5-5";
    public int DailyScanHour { get; set; } = 9;
    public bool DailyScan { get; set; }
}

public sealed class AvData
{
    public int Version { get; set; } = 1;
    public List<Employer> Employers { get; set; } = [];
    public List<Lead> Leads { get; set; } = [];
    public List<SourceStatus> Sources { get; set; } = [];
    public List<Lead> RotaQueue { get; set; } = [];
    public AvSettings Settings { get; set; } = new();
    public DateTime? LastOsm { get; set; }
    public DateTime? LastScan { get; set; }
    public int DirectoryNextId { get; set; } = 1;
    public int DirectoryMaxId { get; set; }
    public DateTime? LastZoneLists { get; set; }
}
