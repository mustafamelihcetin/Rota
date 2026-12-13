namespace Rota.Core;

/// <summary>Interview preparation built from the posting: likely questions per skill, standard questions, and questions to ask.</summary>
public static class InterviewPrep
{
    public sealed record Section(string Title, List<string> Items);

    private static readonly Dictionary<string, (string Tr, string En)> SkillQuestions = new()
    {
        ["C#"] = ("C#'ta async/await nasıl çalışır, deadlock'a ne yol açar?", "How does async/await work in C#, and what causes deadlocks?"),
        [".NET"] = (".NET'te dependency injection ve servis ömürlerini (scoped/transient/singleton) anlat.", "Explain dependency injection and service lifetimes in .NET."),
        ["WPF"] = ("WPF'te MVVM'i ve veri bağlamanın nasıl çalıştığını anlat.", "Explain MVVM and how data binding works in WPF."),
        ["Java"] = ("Java'da garbage collection ve bellek sızıntılarını nasıl ele alırsın?", "How do you deal with garbage collection and memory leaks in Java?"),
        ["Python"] = ("Python'da GIL nedir, eşzamanlılığı nasıl sağlarsın?", "What is the GIL and how do you achieve concurrency in Python?"),
        ["JavaScript"] = ("Event loop'u ve promise'leri açıkla.", "Explain the event loop and promises."),
        ["TypeScript"] = ("TypeScript'te generic'leri ve tip daraltmayı örnekle.", "Give examples of generics and type narrowing in TypeScript."),
        ["React"] = ("React'te gereksiz render'ları nasıl önlersin? useEffect tuzakları neler?", "How do you avoid needless renders in React? What are useEffect pitfalls?"),
        ["SQL"] = ("Yavaş bir sorguyu nasıl analiz edip hızlandırırsın? İndeksler ne zaman zarar verir?", "How do you diagnose and speed up a slow query? When do indexes hurt?"),
        ["Docker"] = ("Bir uygulamayı nasıl containerize edersin? İmaj boyutunu nasıl küçültürsün?", "How would you containerize an app and keep the image small?"),
        ["Kubernetes"] = ("Pod, deployment ve service farkını; sıfır kesintili dağıtımı anlat.", "Explain pods, deployments, services and zero-downtime rollouts."),
        ["CI/CD"] = ("Kurduğun ya da iyileştirdiğin bir CI/CD hattını anlat.", "Describe a CI/CD pipeline you built or improved."),
        ["Git"] = ("Merge ile rebase farkı; zor bir conflict'i nasıl çözdün?", "Merge vs rebase; how did you resolve a hard conflict?"),
        ["REST API"] = ("İyi bir REST API tasarımı nasıl olur? Versiyonlama ve hata yanıtları?", "What makes a good REST API? Versioning and error responses?"),
        ["Microservices"] = ("Mikroservislerde veri tutarlılığını ve servisler arası iletişimi nasıl yönetirsin?", "How do you handle data consistency and communication between microservices?"),
        ["Unit testing"] = ("Neyi test edersin, neyi etmezsin? Mock'u ne zaman kullanırsın?", "What do you test and what not? When do you mock?"),
        ["System design"] = ("Basit bir URL kısaltıcıyı ölçeklenebilir şekilde tasarla.", "Design a scalable URL shortener."),
        ["Design patterns"] = ("SOLID ilkelerinden birini gerçek bir örnekle anlat.", "Explain one SOLID principle with a real example."),
        ["Agile"] = ("Bir sprint'te işler yetişmeyince ne yaptınız?", "What did your team do when a sprint slipped?"),
        ["AWS"] = ("AWS'de kullandığın servisler ve maliyeti nasıl kontrol ettiğin.", "Which AWS services have you used, and how did you control cost?"),
        ["Azure"] = ("Azure'da dağıttığın bir uygulamanın mimarisini anlat.", "Walk through the architecture of an app you deployed on Azure."),
        ["Machine learning"] = ("Overfitting'i nasıl fark eder, nasıl önlersin?", "How do you spot and prevent overfitting?"),
        ["English"] = ("Kendini ve son projeni İngilizce anlat (2 dakika).", "Introduce yourself and your last project in English (2 minutes)."),
    };

    public static List<Section> For(JobApplication a, bool tr)
    {
        var skillQs = a.Skills.Where(SkillQuestions.ContainsKey).Select(s => $"{s}: " + (tr ? SkillQuestions[s].Tr : SkillQuestions[s].En)).ToList();
        foreach (var s in a.Skills.Where(s => !SkillQuestions.ContainsKey(s)).Take(4))
            skillQs.Add(tr ? $"{s}: Bunu kullandığın bir projeyi ve karşılaştığın bir zorluğu anlat." : $"{s}: Describe a project where you used it and a problem you hit.");

        var company = a.Company.Length > 0 ? a.Company : (tr ? "şirket" : "the company");
        var sections = new List<Section>
        {
            new(tr ? "İlandan çıkan teknik sorular" : "Technical questions from the posting",
                skillQs.Count > 0 ? skillQs : [tr ? "İlanda tanınan bir beceri yok; ilan metnini ekleyince sorular burada çıkar." : "No known skills in the posting yet; add its text and questions appear here."]),
            new(tr ? "Hemen her görüşmede" : "Asked almost every time", tr
                ? [$"Kendinden bahset — 90 saniyede, bu role bağlayarak.", $"Neden {company}? Neden bu rol?", "Seni en çok zorlayan proje neydi, nasıl çözdün? (Durum–Görev–Eylem–Sonuç)",
                   "Bir hatanı ve ondan ne öğrendiğini anlat.", "Ekipte bir anlaşmazlığı nasıl çözdün?", "Maaş beklentin nedir? (aralık ver, araştırmana dayan)"]
                : ["Tell me about yourself — 90 seconds, tied to this role.", $"Why {company}? Why this role?", "Your hardest project and how you solved it (Situation–Task–Action–Result).",
                   "A mistake you made and what you learned.", "How you resolved a disagreement on a team.", "Salary expectations? (give a researched range)"]),
            new(tr ? "Senin sorabileceklerin" : "Questions you can ask", tr
                ? ["Bu rolde ilk 3 ayda başarı neye benziyor?", "Ekip nasıl çalışıyor; kod incelemesi ve dağıtım süreci nasıl?", "Ekibin şu an en büyük zorluğu ne?", "Süreçte sonraki adımlar neler?"]
                : ["What does success look like in the first 3 months?", "How does the team work — code review and releases?", "What's the team's biggest challenge right now?", "What are the next steps in the process?"]),
            new(tr ? "Görüşmeden önce" : "Before the interview", tr
                ? ["İlan metnini bir kez daha oku (Rota'da arşivli).", $"{company} hakkında son haberleri ve ürünlerini incele.", "CV'ndeki her maddeyi bir örnekle anlatabildiğinden emin ol.", "Bağlantı/adres, saat ve görüşmecinin adını kontrol et."]
                : ["Re-read the posting (archived in Rota).", $"Check recent news and products of {company}.", "Make sure every CV bullet has a story behind it.", "Confirm link/address, time and the interviewer's name."]),
        };
        return sections;
    }
}
