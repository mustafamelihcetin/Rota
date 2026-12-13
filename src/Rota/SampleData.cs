using Rota.Core;

namespace Rota;

/// <summary>Made-up sample data for "try with sample data" and screenshots. Fictional companies only.</summary>
internal static class SampleData
{
    public static RotaData Create(DateOnly today)
    {
        DateOnly D(int days) => today.AddDays(days);
        JobApplication A(string company, string role, string loc, WorkMode mode, Source src, string cv, params (int Day, Stage Stage)[] path)
        {
            var a = new JobApplication { Company = company, Role = role, Location = loc, WorkMode = mode, Source = src, CvVersion = cv, Created = D(path[0].Day) };
            a.History.Add(new StageChange { On = D(path[0].Day), Stage = path[0].Stage });
            a.Stage = path[0].Stage;
            if (a.Stage == Stage.Applied) a.AppliedOn = D(path[0].Day);
            foreach (var (day, stage) in path.Skip(1)) a.MoveTo(stage, D(day));
            return a;
        }

        const string backend = "Backend", general = "General";
        var apps = new List<JobApplication>
        {
            A("Contoso", "Backend Developer", "İstanbul", WorkMode.Hybrid, Source.LinkedIn, backend, (-9, Stage.Applied)),
            A("Northwind Traders", ".NET Engineer", "İstanbul", WorkMode.Remote, Source.Referral, backend, (-5, Stage.Applied)),
            A("Fabrikam", "Software Engineer", "Ankara", WorkMode.OnSite, Source.KariyerNet, general, (-16, Stage.Applied), (-6, Stage.Interview)),
            A("Litware", "Full-stack Developer", "İzmir", WorkMode.Hybrid, Source.CompanySite, general, (-20, Stage.Applied), (-12, Stage.Interview)),
            A("Adatum", "Junior Developer", "İstanbul", WorkMode.OnSite, Source.KariyerNet, backend, (-1, Stage.Saved)),
            A("Tailspin Toys", "Game Tools Developer", "Remote", WorkMode.Remote, Source.LinkedIn, general, (-3, Stage.Saved)),
            A("Woodgrove Bank", "Software Developer", "İstanbul", WorkMode.OnSite, Source.LinkedIn, general, (-44, Stage.Applied)),
            A("Proseware", "Desktop Developer (WPF)", "Remote", WorkMode.Remote, Source.Referral, backend, (-30, Stage.Applied), (-21, Stage.Interview), (-1, Stage.Offer)),
            A("Wingtip", "QA Automation Engineer", "Bursa", WorkMode.Hybrid, Source.KariyerNet, general, (-25, Stage.Applied), (-14, Stage.Rejected)),
            A("Alpine Ski House", "Mobile Developer", "Remote", WorkMode.Remote, Source.LinkedIn, general, (-2, Stage.Applied)),
            A("Margie's Travel", "Software Engineer", "Antalya", WorkMode.OnSite, Source.CompanySite, general, (-1, Stage.Applied)),
            A("Coho Winery", "Data Engineer", "İzmir", WorkMode.Hybrid, Source.LinkedIn, general, (-38, Stage.Applied), (-29, Stage.Rejected)),
            A("Lucerne Publishing", "Backend Engineer", "Remote", WorkMode.Remote, Source.Referral, backend, (-27, Stage.Applied), (-22, Stage.Interview), (-15, Stage.Rejected)),
            A("Trey Research", ".NET Developer", "Ankara", WorkMode.Hybrid, Source.Referral, backend, (-19, Stage.Applied), (-13, Stage.Interview)),
            A("Graphic Design Institute", "Frontend Developer", "İstanbul", WorkMode.OnSite, Source.KariyerNet, general, (-33, Stage.Applied), (-26, Stage.Rejected)),
        };

        apps[0].FollowUps = 0;
        apps[6].FollowUps = 1;
        apps[2].InterviewOn = D(2);
        apps[3].InterviewOn = D(-1);
        apps[13].InterviewOn = D(5);
        apps[4].Deadline = D(3);
        apps[5].Deadline = D(9);
        apps[7].Salary = "₺95.000 / ay";

        string[][] skills =
        [
            ["C#", ".NET", "PostgreSQL", "Docker", "REST API", "English"], ["C#", ".NET", "Azure", "Microservices", "Unit testing"],
            ["Java", "Spring", "SQL", "Git", "Agile"], ["TypeScript", "React", "Node.js", "Docker"], ["C#", "SQL", "Git"],
            ["C++", "Unity", "Python"], ["Java", "SQL", "Kafka", "Kubernetes"], ["C#", "WPF", ".NET", "Design patterns", "English"],
            ["Python", "Test automation", "CI/CD"], ["Python", "SQL", "Kafka"], ["C#", ".NET", "Docker", "Kubernetes"],
            ["C#", ".NET", "SQL Server", "Entity Framework"], ["TypeScript", "React", "HTML/CSS", "Figma"], ["Kotlin", "Android", "Git"], ["JavaScript", "React"],
        ];
        // Map skill lists to apps in order of creation above (same count).
        var order = new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 };
        int[] fits = [82, 76, 58, 64, 88, 41, 52, 90, 49, 55, 73, 86, 61, 70, 66];
        foreach (var i in order) { apps[i].Skills = [.. skills[i]]; apps[i].Fit = fits[i]; }
        apps[0].Posting = "Contoso is looking for a Backend Developer to build APIs in C# and .NET.\n\nYou will:\n• design REST APIs\n• work with PostgreSQL and Docker\n• collaborate in English with a distributed team\n\nHybrid, İstanbul.";

        return new RotaData
        {
            Applications = apps,
            Cvs = [new CvProfile { Name = backend, Text = "C# .NET SQL Docker REST API Git English" }, new CvProfile { Name = general, Text = "Java Python SQL Git React" }],
            Settings = new Settings { WeeklyGoal = 5 },
        };
    }
}
