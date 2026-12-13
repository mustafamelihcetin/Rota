using Rota.Core;

namespace Rota;

/// <summary>Made-up demo data for the design shell. Fictional companies only — never real people or real applications.</summary>
internal static class SampleData
{
    public static List<JobApplication> Create(DateOnly today)
    {
        DateOnly D(int days) => today.AddDays(days);
        return
        [
            new() { Company = "Contoso", Role = "Backend Developer", Location = "İstanbul", Source = Source.LinkedIn, Stage = Stage.Applied, AppliedOn = D(-9), Fit = 82 },
            new() { Company = "Northwind Traders", Role = ".NET Engineer", Location = "Remote", Source = Source.Referral, Stage = Stage.Applied, AppliedOn = D(-5), Fit = 76 },
            new() { Company = "Fabrikam", Role = "Software Engineer", Location = "Ankara", Source = Source.KariyerNet, Stage = Stage.Interview, AppliedOn = D(-16), InterviewOn = D(2), Fit = 71 },
            new() { Company = "Litware", Role = "Full-stack Developer", Location = "İzmir", Source = Source.CompanySite, Stage = Stage.Interview, AppliedOn = D(-20), InterviewOn = D(-1), Fit = 64 },
            new() { Company = "Adatum", Role = "Junior Developer", Location = "İstanbul", Source = Source.KariyerNet, Stage = Stage.Saved, Deadline = D(3), Fit = 88 },
            new() { Company = "Tailspin Toys", Role = "Game Tools Developer", Location = "Remote", Source = Source.LinkedIn, Stage = Stage.Saved, Deadline = D(9), Fit = 58 },
            new() { Company = "Woodgrove Bank", Role = "Software Developer", Location = "İstanbul", Source = Source.LinkedIn, Stage = Stage.Applied, AppliedOn = D(-44), FollowUps = 1, Fit = 61 },
            new() { Company = "Proseware", Role = "Desktop Developer (WPF)", Location = "Remote", Source = Source.Referral, Stage = Stage.Offer, AppliedOn = D(-30), LastContact = D(-1), Fit = 90 },
            new() { Company = "Wingtip", Role = "QA Automation Engineer", Location = "Bursa", Source = Source.KariyerNet, Stage = Stage.Rejected, AppliedOn = D(-25), Fit = 49 },
            new() { Company = "Alpine Ski House", Role = "Mobile Developer", Location = "Remote", Source = Source.LinkedIn, Stage = Stage.Applied, AppliedOn = D(-2), Fit = 73 },
            new() { Company = "Margie's Travel", Role = "Software Engineer", Location = "Antalya", Source = Source.CompanySite, Stage = Stage.Applied, AppliedOn = D(-1), Fit = 67 },
        ];
    }
}
