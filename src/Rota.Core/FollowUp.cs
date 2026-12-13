namespace Rota.Core;

public enum NextKind { ApplyBeforeDeadline, FollowUp, ThankYou, ConsiderSilent, Prepare, RespondToOffer }

/// <summary>The one thing to do next for an application, and when.</summary>
public sealed record NextStep(NextKind Kind, DateOnly Due, int DaysWaiting);

/// <summary>
/// Default follow-up rules (see docs/PLAN.md): a cold application is followed up on day 8,
/// a referral on day 5; after an interview a thank-you within 2 days, then a follow-up on day 7;
/// after 2 follow-ups or 42 silent days, suggest moving it to Silent.
/// </summary>
public static class FollowUp
{
    public const int ColdDays = 8, ReferralDays = 5, ThankYouDays = 2, AfterInterviewDays = 7, SilentDays = 42, MaxFollowUps = 2;

    public static NextStep? Next(JobApplication a, DateOnly today)
    {
        switch (a.Stage)
        {
            case Stage.Saved:
                return a.Deadline is { } d ? new NextStep(NextKind.ApplyBeforeDeadline, d.AddDays(-1), 0) : null;
            case Stage.Offer:
                return new NextStep(NextKind.RespondToOffer, (a.LastContact ?? today).AddDays(3), 0);
            case Stage.Interview when a.InterviewOn is { } iv && iv >= today:
                return new NextStep(NextKind.Prepare, iv.AddDays(-1), 0);
            case Stage.Interview when a.InterviewOn is { } iv:
                var sinceIv = today.DayNumber - (a.LastContact is { } lc && lc > iv ? lc : iv).DayNumber;
                return a.LastContact is { } c && c >= iv
                    ? new NextStep(NextKind.FollowUp, c.AddDays(AfterInterviewDays), sinceIv)
                    : new NextStep(NextKind.ThankYou, iv.AddDays(ThankYouDays), sinceIv);
            case Stage.Applied when a.AppliedOn is { } ap:
                var last = a.LastContact is { } l && l > ap ? l : ap;
                var waiting = today.DayNumber - last.DayNumber;
                if (a.FollowUps >= MaxFollowUps || today.DayNumber - ap.DayNumber >= SilentDays)
                    return new NextStep(NextKind.ConsiderSilent, today, waiting);
                var gap = a.Source == Source.Referral ? ReferralDays : ColdDays;
                return new NextStep(NextKind.FollowUp, last.AddDays(gap), waiting);
            default:
                return null;
        }
    }
}
