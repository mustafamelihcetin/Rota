namespace Rota.Core;

public enum Stage { Saved, Applied, Interview, Offer, Rejected, Withdrawn, Silent }

public enum Source { Other, LinkedIn, KariyerNet, Referral, CompanySite }

public enum WorkMode { Unknown, OnSite, Hybrid, Remote }

public sealed class StageChange
{
    public DateOnly On { get; set; }
    public Stage Stage { get; set; }
}

public sealed class JobApplication
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Company { get; set; } = "";
    public string Role { get; set; } = "";
    public string Location { get; set; } = "";
    public WorkMode WorkMode { get; set; }
    public Source Source { get; set; }
    public Stage Stage { get; set; }
    public string Url { get; set; } = "";
    public string Posting { get; set; } = "";
    public List<string> Skills { get; set; } = [];
    public string Salary { get; set; } = "";
    public string Contact { get; set; } = "";
    public string Notes { get; set; } = "";
    public string CvVersion { get; set; } = "";
    public string Folder { get; set; } = "";
    public DateOnly Created { get; set; }
    public DateOnly? AppliedOn { get; set; }
    public DateOnly? Deadline { get; set; }
    /// <summary>Set when a saved posting's page says it was taken down (checked by the morning search).</summary>
    public DateOnly? PostingGoneOn { get; set; }
    public DateOnly? LastContact { get; set; }
    public DateOnly? InterviewOn { get; set; }
    public DateOnly? SnoozedUntil { get; set; }
    public int FollowUps { get; set; }
    public int? Fit { get; set; }
    public List<StageChange> History { get; set; } = [];

    public static bool IsOpen(Stage s) => s is Stage.Saved or Stage.Applied or Stage.Interview or Stage.Offer;

    /// <summary>Moves to a new stage and records it; applying sets the applied date.</summary>
    public void MoveTo(Stage stage, DateOnly on)
    {
        if (stage == Stage) return;
        Stage = stage;
        if (stage == Stage.Applied && AppliedOn is null) AppliedOn = on;
        if (stage is Stage.Interview or Stage.Offer or Stage.Rejected) LastContact = on;
        SnoozedUntil = null;
        History.Add(new StageChange { On = on, Stage = stage });
    }
}

public sealed class CvProfile
{
    public string Name { get; set; } = "";
    public string Text { get; set; } = "";
}

public sealed class Settings
{
    public int WeeklyGoal { get; set; } = 5;
    public bool DemoDismissed { get; set; }
    /// <summary>Hints the user has closed or acted on; each shows at most until then.</summary>
    public List<string> TipsDone { get; set; } = [];
}

/// <summary>Everything Rota stores. Lives only in %LOCALAPPDATA%\Rota.</summary>
public sealed class RotaData
{
    public int Version { get; set; } = 1;
    public List<JobApplication> Applications { get; set; } = [];
    public List<CvProfile> Cvs { get; set; } = [];
    public Settings Settings { get; set; } = new();
}
