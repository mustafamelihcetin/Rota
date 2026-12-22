namespace Rota.Core;

public enum NextKind { ApplyBeforeDeadline, FollowUp, ThankYou, ConsiderSilent, Prepare, RespondToOffer, PostingGone }

/// <summary>The one thing to do next for an application, and when.</summary>
public sealed record NextStep(NextKind Kind, DateOnly Due, int DaysWaiting);

/// <summary>
/// Follow-up rules (see docs/PLAN.md): a cold application is followed up on day 8,
/// a referral on day 5; after an interview a thank-you within 2 days, then a follow-up on day 7;
/// after 2 follow-ups or 42 silent days, suggest moving it to Silent. Once enough replies are
/// recorded, the cold gap follows the user's own median reply time (see <see cref="Insights.LearnedGap"/>).
/// </summary>
public static class FollowUp
{
    public const int ColdDays = 8, ReferralDays = 5, ThankYouDays = 2, AfterInterviewDays = 7, SilentDays = 42, MaxFollowUps = 2;

    public static NextStep? Next(JobApplication a, DateOnly today, int coldDays = ColdDays)
    {
        var step = Raw(a, today, coldDays);
        if (step is null || a.SnoozedUntil is not { } s || s <= step.Due) return step;
        return step with { Due = s };
    }

    private static NextStep? Raw(JobApplication a, DateOnly today, int coldDays)
    {
        switch (a.Stage)
        {
            case Stage.Saved when a.PostingGoneOn is { } gone:
                return new NextStep(NextKind.PostingGone, gone, 0);
            case Stage.Saved:
                return a.Deadline is { } d ? new NextStep(NextKind.ApplyBeforeDeadline, d.AddDays(-1), 0) : null;
            case Stage.Offer:
                return new NextStep(NextKind.RespondToOffer, (a.LastContact ?? today).AddDays(3), 0);
            case Stage.Interview when a.InterviewOn is { } iv && iv >= today:
                return new NextStep(NextKind.Prepare, iv.AddDays(-1), 0);
            case Stage.Interview when a.InterviewOn is { } iv:
                var sinceIv = today.DayNumber - (a.LastContact is { } lc && lc > iv ? lc : iv).DayNumber;
                return a.LastContact is { } c && c > iv
                    ? new NextStep(NextKind.FollowUp, c.AddDays(AfterInterviewDays), sinceIv)
                    : new NextStep(NextKind.ThankYou, iv.AddDays(ThankYouDays), sinceIv);
            case Stage.Applied when a.AppliedOn is { } ap:
                var last = a.LastContact is { } l && l > ap ? l : ap;
                var waiting = today.DayNumber - last.DayNumber;
                if (a.FollowUps >= MaxFollowUps || today.DayNumber - ap.DayNumber >= SilentDays)
                    return new NextStep(NextKind.ConsiderSilent, today, waiting);
                var gap = a.Source == Source.Referral ? Math.Min(ReferralDays, coldDays) : coldDays;
                return new NextStep(NextKind.FollowUp, last.AddDays(gap), waiting);
            default:
                return null;
        }
    }

    /// <summary>Records that the step was done today.</summary>
    public static void Complete(JobApplication a, NextKind kind, DateOnly today)
    {
        switch (kind)
        {
            case NextKind.FollowUp: a.FollowUps++; a.LastContact = today; break;
            case NextKind.ThankYou: a.LastContact = today; break;
            case NextKind.ConsiderSilent: a.MoveTo(Stage.Silent, today); break;
            case NextKind.PostingGone: a.MoveTo(Stage.Withdrawn, today); break;
            case NextKind.ApplyBeforeDeadline: a.MoveTo(Stage.Applied, today); break;
        }
        a.SnoozedUntil = null;
    }

    public static void Snooze(JobApplication a, DateOnly today, int days = 2) => a.SnoozedUntil = today.AddDays(days);
}
