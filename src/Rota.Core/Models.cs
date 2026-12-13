namespace Rota.Core;

public enum Stage { Saved, Applied, Interview, Offer, Rejected, Withdrawn, Silent }

public enum Source { Other, LinkedIn, KariyerNet, Referral, CompanySite }

public sealed class JobApplication
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Company { get; set; } = "";
    public string Role { get; set; } = "";
    public string Location { get; set; } = "";
    public Source Source { get; set; }
    public Stage Stage { get; set; }
    public DateOnly? AppliedOn { get; set; }
    public DateOnly? Deadline { get; set; }
    public DateOnly? LastContact { get; set; }
    public DateOnly? InterviewOn { get; set; }
    public int FollowUps { get; set; }
    public int? Fit { get; set; }

    public static bool IsOpen(Stage s) => s is Stage.Saved or Stage.Applied or Stage.Interview or Stage.Offer;
}
