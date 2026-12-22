using Rota.Core;

namespace Rota.Tests;

public class FollowUpTests
{
    private static readonly DateOnly Today = new(2026, 3, 20);

    private static JobApplication Applied(int daysAgo, Source source = Source.LinkedIn) =>
        new() { Company = "Contoso", Role = "Developer", Stage = Stage.Applied, Source = source, AppliedOn = Today.AddDays(-daysAgo) };

    [Fact]
    public void Cold_application_is_followed_up_on_day_8()
    {
        var n = FollowUp.Next(Applied(3), Today)!;
        Assert.Equal(NextKind.FollowUp, n.Kind);
        Assert.Equal(Today.AddDays(5), n.Due);
        Assert.Equal(3, n.DaysWaiting);
    }

    [Fact]
    public void Referral_is_followed_up_sooner()
    {
        var n = FollowUp.Next(Applied(3, Source.Referral), Today)!;
        Assert.Equal(Today.AddDays(2), n.Due);
    }

    [Fact]
    public void Long_silence_suggests_moving_to_silent()
    {
        Assert.Equal(NextKind.ConsiderSilent, FollowUp.Next(Applied(42), Today)!.Kind);
        var twice = Applied(10); twice.FollowUps = 2;
        Assert.Equal(NextKind.ConsiderSilent, FollowUp.Next(twice, Today)!.Kind);
    }

    [Fact]
    public void Past_interview_without_contact_asks_for_thank_you()
    {
        var a = new JobApplication { Stage = Stage.Interview, InterviewOn = Today.AddDays(-1) };
        var n = FollowUp.Next(a, Today)!;
        Assert.Equal(NextKind.ThankYou, n.Kind);
        Assert.Equal(Today.AddDays(1), n.Due);
    }

    [Fact]
    public void Upcoming_interview_asks_to_prepare_the_day_before()
    {
        var a = new JobApplication { Stage = Stage.Interview, InterviewOn = Today.AddDays(4) };
        Assert.Equal(new NextStep(NextKind.Prepare, Today.AddDays(3), 0), FollowUp.Next(a, Today));
    }

    [Fact]
    public void Closed_applications_have_no_next_step()
    {
        Assert.Null(FollowUp.Next(new JobApplication { Stage = Stage.Rejected }, Today));
    }

    [Fact]
    public void A_removed_saved_posting_offers_to_close()
    {
        var a = new JobApplication { Company = "X", Stage = Stage.Saved, PostingGoneOn = Today };
        Assert.Equal(NextKind.PostingGone, FollowUp.Next(a, Today)!.Kind);
        FollowUp.Complete(a, NextKind.PostingGone, Today);
        Assert.Equal(Stage.Withdrawn, a.Stage);
    }
}
