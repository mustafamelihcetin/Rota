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
        // Beyond IT: what postings in education, health, kitchens, offices, sales, logistics and production ask for.
        ("Teaching", ["öğretmen", "öğretmenlik", "teacher", "teaching", "eğitmen", "trainer", "ders anlatımı"]),
        ("Pedagogical formation", ["pedagojik formasyon", "formasyon", "pedagogy", "pedagoji"]),
        ("Curriculum", ["müfredat", "curriculum", "ders planı", "lesson plan"]),
        ("Classroom management", ["sınıf yönetimi", "classroom management"]),
        ("History", ["tarih öğretmeni", "tarih bölümü", "tarih lisans", "history teacher", "history"]), ("Social studies", ["sosyal bilgiler", "social studies"]),
        ("Exam preparation", ["lgs", "yks", "kpss", "sınav hazırlık", "exam preparation"]),
        ("Archive and museum", ["arşiv", "archive", "müze", "museum", "kütüphane", "library"]),
        ("Tourist guiding", ["turist rehberi", "rehberlik", "tour guide", "tourist guide"]),
        ("Patient care", ["hasta bakımı", "patient care", "hemşire", "nurse", "hasta bakıcı"]),
        ("First aid", ["ilk yardım", "first aid"]),
        ("Kitchen", ["mutfak", "kitchen", "aşçı", "cook", "chef", "şef", "aşçı yardımcısı", "commis"]),
        ("Food hygiene", ["gıda hijyeni", "hijyen belgesi", "food hygiene", "haccp"]),
        ("Service", ["servis elemanı", "garson", "waiter", "komi", "barista"]),
        ("Customer service", ["müşteri hizmetleri", "customer service", "çağrı merkezi", "call center", "müşteri temsilcisi"]),
        ("Sales", ["satış", "sales", "satış danışmanı", "mağaza", "retail", "perakende"]),
        ("Cashier", ["kasiyer", "cashier"]),
        ("Accounting", ["muhasebe", "accounting", "ön muhasebe", "bordro", "payroll", "fatura", "invoice"]),
        ("Accounting software", ["logo tiger", "logo go", "netsis", "mikro yazılım", "luca"]),
        ("Office work", ["ofis elemanı", "ofis asistanı", "sekreter", "secretary", "büro elemanı", "idari işler", "administrative assistant"]),
        ("MS Office", ["ms office", "microsoft office", "word", "powerpoint", "office programları"]),
        ("Human resources", ["insan kaynakları", "human resources", "işe alım", "recruitment", "özlük"]),
        ("Warehouse", ["depo", "warehouse", "stok", "stock", "sevkiyat", "shipping", "lojistik", "logistics"]),
        ("Forklift", ["forklift", "forklift belgesi", "istif"]),
        ("Driving licence", ["ehliyet", "driving licence", "driver's license", "b sınıfı", "src belgesi"]),
        ("Production", ["üretim operatörü", "üretim personeli", "production operator", "makine operatörü", "cnc operatörü", "montaj", "assembly"]),
        ("Quality", ["kalite kontrol", "quality control", "kalite güvence", "quality assurance", "iso 9001"]),
        ("Occupational safety", ["iş güvenliği", "isg", "occupational safety", "hse"]),
        ("Technical drawing", ["teknik resim", "autocad", "solidworks", "technical drawing"]),
        ("Maintenance", ["bakım onarım", "maintenance technician", "elektrik teknisyeni", "electrician", "mekanik bakım"]),
        ("Hotel", ["otel", "hotel", "resepsiyon", "reception", "ön büro", "front office", "kat hizmetleri", "housekeeping"]),
        ("Law", ["hukuk", "law", "avukat", "lawyer", "legal", "dava", "sözleşme"]),
        ("Writing and editing", ["editör", "editor", "içerik üretimi", "content writer", "metin yazarı", "copywriter", "redaksiyon"]),
        ("Social media", ["sosyal medya", "social media", "instagram"]),
        ("Graphic design", ["grafik tasarım", "graphic design", "photoshop", "illustrator", "canva"]),
        ("Child care", ["çocuk bakımı", "child care", "anaokulu", "kindergarten", "kreş", "okul öncesi"]),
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

    private static readonly HashSet<string> Stop = new(StringComparer.Ordinal)
    {
        "ve", "ile", "icin", "olan", "olarak", "veya", "bir", "bu", "en", "az", "cok", "gibi", "her", "tum", "daha", "kadar", "uzere", "sahip",
        "the", "and", "for", "with", "you", "our", "are", "will", "have", "from", "that", "this", "your", "who", "work", "experience",
        "aranan", "nitelikler", "nitelik", "genel", "is", "tanimi", "aday", "adaylar", "deneyimli", "deneyim", "tercih", "sebebidir",
        "edilecektir", "bulunan", "yapacak", "calisacak", "sirketimiz", "firmamiz", "bunyemizde", "bunyesinde", "yil", "yillik", "tam",
        "zamanli", "pozisyon", "pozisyonu", "ilan", "basvuru", "konusunda", "alaninda", "iyi", "derecede", "bilen", "bilgisi", "bilgisine",
    };

    private static List<string> Words(string text) =>
        Normalize(text).Replace('ş', 's').Replace('ğ', 'g').Replace('ü', 'u').Replace('ö', 'o').Replace('ç', 'c')
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 4 && !Stop.Contains(w) && !w.All(char.IsDigit)).ToList();

    /// <summary>
    /// Fit of a CV to any posting, IT or not: the share of the posting's skills the CV has when it names enough of them;
    /// otherwise the share of the posting's content words (first 5 letters, so Turkish endings don't hide a match) found in the CV.
    /// Null when the posting says too little to judge.
    /// </summary>
    public static int? FitText(string posting, string cvText)
    {
        if (string.IsNullOrWhiteSpace(posting) || string.IsNullOrWhiteSpace(cvText)) return null;
        var skills = Find(posting);
        if (skills.Count >= 3) return Fit(skills, cvText)?.Score;
        static string Stem(string w) => w.Length > 5 ? w[..5] : w;
        var want = Words(posting).Select(Stem).GroupBy(w => w).OrderByDescending(g => g.Count()).Take(30).Select(g => g.Key).ToList();
        if (want.Count < 8) return skills.Count > 0 ? Fit(skills, cvText)?.Score : null;
        var have = Words(cvText).Select(Stem).ToHashSet();
        var words = 100.0 * want.Count(have.Contains) / want.Count;
        var skill = skills.Count > 0 ? Fit(skills, cvText)!.Score : words;
        // Raw word overlap runs low even for a good CV; scale so about half the words in common reads as a strong fit.
        return (int)Math.Round(Math.Min(100, (skill + Math.Min(100, words * 1.8)) / 2));
    }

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
