using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Rota.Core;

/// <summary>
/// Finds known skills in free text (TR/EN) and scores how well a CV covers a posting.
/// Works fully offline from a built-in dictionary: canonical name → aliases.
/// </summary>
public static class Skills
{
    private static readonly (string Name, string[] Aliases)[] Dictionary =
    [
        ("C#", ["c#", "csharp", "c sharp"]), (".NET", [".net", "dotnet", ".net core", "asp.net", "asp.net core"]),
        ("WPF", ["wpf"]), ("Java", ["java"]), ("Spring", ["spring", "spring boot"]), ("Kotlin", ["kotlin"]),
        ("Python", ["python"]), ("Django", ["django"]), ("FastAPI", ["fastapi"]), ("Flask", ["flask"]),
        ("JavaScript", ["javascript", "js", "ecmascript"]), ("TypeScript", ["typescript", "ts"]),
        ("React", ["react", "react.js", "reactjs"]), ("Angular", ["angular"]), ("Vue", ["vue", "vue.js", "vuejs"]),
        ("Node.js", ["node", "node.js", "nodejs"]), ("Next.js", ["next.js", "nextjs"]),
        ("HTML/CSS", ["html", "css", "scss", "sass"]), ("Tailwind", ["tailwind", "tailwindcss"]),
        ("Go", ["golang", "go lang"]), ("Rust", ["rust"]), ("C++", ["c++", "cpp"]), ("C", ["c dili", "c language"]),
        ("PHP", ["php"]), ("Laravel", ["laravel"]), ("Ruby", ["ruby", "rails", "ruby on rails"]),
        ("Swift", ["swift", "swiftui"]), ("Flutter", ["flutter", "dart"]), ("React Native", ["react native"]),
        ("Android", ["android"]), ("iOS", ["ios"]), ("Unity", ["unity", "unity3d"]),
        ("SQL", ["sql", "t-sql", "pl/sql"]), ("PostgreSQL", ["postgresql", "postgres"]), ("MySQL", ["mysql"]),
        ("SQL Server", ["sql server", "mssql"]), ("MongoDB", ["mongodb", "mongo"]), ("Redis", ["redis"]),
        ("Elasticsearch", ["elasticsearch", "elastic"]), ("Kafka", ["kafka"]), ("RabbitMQ", ["rabbitmq"]),
        ("Docker", ["docker", "container", "konteyner"]), ("Kubernetes", ["kubernetes", "k8s"]),
        ("AWS", ["aws", "amazon web services"]), ("Azure", ["azure"]), ("GCP", ["gcp", "google cloud"]),
        ("CI/CD", ["ci/cd", "ci cd", "continuous integration", "github actions", "gitlab ci", "jenkins", "azure devops"]),
        ("Git", ["git", "github", "gitlab"]), ("Linux", ["linux", "bash", "shell"]), ("Terraform", ["terraform"]),
        ("REST API", ["rest", "restful", "rest api", "web api", "api"]), ("GraphQL", ["graphql"]), ("gRPC", ["grpc"]),
        ("Microservices", ["microservice", "microservices", "mikroservis", "mikro servis"]),
        ("Entity Framework", ["entity framework", "ef core"]), ("LINQ", ["linq"]),
        ("Unit testing", ["unit test", "unit testing", "birim test", "xunit", "nunit", "junit", "jest", "pytest", "tdd"]),
        ("Test automation", ["test automation", "test otomasyonu", "selenium", "playwright", "cypress", "appium"]),
        ("Machine learning", ["machine learning", "makine öğrenmesi", "ml", "deep learning", "derin öğrenme"]),
        ("Data analysis", ["data analysis", "veri analizi", "pandas", "numpy"]), ("Power BI", ["power bi"]), ("Excel", ["excel"]),
        ("LLM", ["llm", "generative ai", "üretken yapay zeka", "openai", "langchain", "rag"]),
        ("Agile", ["agile", "scrum", "kanban", "çevik"]), ("Jira", ["jira"]),
        ("OOP", ["oop", "object oriented", "nesne yönelimli"]), ("Design patterns", ["design patterns", "tasarım desenleri", "solid"]),
        ("Clean code", ["clean code", "temiz kod"]), ("System design", ["system design", "sistem tasarımı"]),
        ("Security", ["security", "güvenlik", "owasp"]), ("Networking", ["networking", "tcp/ip"]),
        ("Figma", ["figma"]), ("UI/UX", ["ui/ux", "ux", "ui design", "kullanıcı deneyimi"]),
        ("English", ["english", "ingilizce"]), ("German", ["german", "almanca"]),
        ("Communication", ["communication", "iletişim"]), ("Teamwork", ["teamwork", "takım çalışması", "ekip çalışması"]),
        ("Problem solving", ["problem solving", "problem çözme"]),
    ];

    private static readonly Regex Separators = new(@"[^\p{L}\p{N}#+./]+", RegexOptions.Compiled);

    /// <summary>Lower-cased, separator-normalised text padded with spaces so aliases match on word boundaries.</summary>
    internal static string Normalize(string text)
    {
        var lower = text.ToLower(CultureInfo.GetCultureInfo("tr-TR")).Replace('ı', 'i');
        lower = lower.Normalize(NormalizationForm.FormC);
        return " " + Separators.Replace(lower, " ") + " ";
    }

    private static bool Has(string norm, string alias)
    {
        var a = Normalize(alias).Trim();
        var idx = norm.IndexOf(" " + a, StringComparison.Ordinal);
        while (idx >= 0)
        {
            var end = idx + 1 + a.Length;
            if (end >= norm.Length || norm[end] is ' ' or '.' or ',') return true;
            idx = norm.IndexOf(" " + a, idx + 1, StringComparison.Ordinal);
        }
        return false;
    }

    /// <summary>Canonical skills mentioned in the text, in dictionary order.</summary>
    public static List<string> Find(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var norm = Normalize(text);
        return Dictionary.Where(d => d.Aliases.Any(a => Has(norm, a))).Select(d => d.Name).ToList();
    }

    public sealed record FitResult(int Score, List<string> Matched, List<string> Missing);

    /// <summary>Share of the posting's skills that the CV mentions (0–100). Null when the posting names no skills.</summary>
    public static FitResult? Fit(IReadOnlyCollection<string> postingSkills, string cvText)
    {
        if (postingSkills.Count == 0 || string.IsNullOrWhiteSpace(cvText)) return null;
        var cv = Find(cvText).ToHashSet();
        var matched = postingSkills.Where(cv.Contains).ToList();
        var missing = postingSkills.Where(s => !cv.Contains(s)).ToList();
        return new FitResult((int)Math.Round(100.0 * matched.Count / postingSkills.Count), matched, missing);
    }
}
