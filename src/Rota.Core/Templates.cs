namespace Rota.Core;

/// <summary>Short, polite message drafts filled in from the application. The user edits and sends them.</summary>
public static class Templates
{
    public sealed record Draft(string Title, string Subject, string Body);

    public static List<Draft> For(JobApplication a, bool tr)
    {
        var role = a.Role.Length > 0 ? a.Role : (tr ? "pozisyon" : "the role");
        var company = a.Company.Length > 0 ? a.Company : (tr ? "şirketiniz" : "your company");
        var applied = a.AppliedOn?.ToString(tr ? "d MMMM" : "MMMM d", System.Globalization.CultureInfo.GetCultureInfo(tr ? "tr-TR" : "en-US")) ?? "";
        var skills = a.Skills.Take(2).ToList();
        var skillLine = skills.Count == 0 ? "" : tr
            ? $" Özellikle {string.Join(" ve ", skills)} tarafındaki deneyimimin ekibinize katkı sağlayacağını düşünüyorum."
            : $" I believe my experience with {string.Join(" and ", skills)} would be a good fit for the team.";
        var list = new List<Draft>();

        if (tr)
        {
            list.Add(new("Takip mesajı", $"{role} başvurusu hakkında",
                $"Merhaba,\n\n{(applied.Length > 0 ? applied + " tarihinde " : "")}{company} bünyesindeki {role} pozisyonuna başvurmuştum. " +
                $"Pozisyona olan ilgim devam ediyor ve sürecin hangi aşamada olduğunu öğrenmek isterim.{skillLine}\n\n" +
                "Ek bilgi ya da belge gerekirse memnuniyetle iletirim.\n\nİyi çalışmalar dilerim."));
            list.Add(new("Görüşme sonrası teşekkür", $"Görüşme için teşekkürler — {role}",
                $"Merhaba,\n\nBugünkü görüşme için zaman ayırdığınız için teşekkür ederim. {company} ekibini ve {role} rolünü daha yakından tanımak çok keyifliydi." +
                $"{skillLine}\n\nSürecin devamında sizden haber almayı umuyorum.\n\nSaygılarımla."));
            list.Add(new("Teklife yanıt (süre isteme)", $"{role} teklifi",
                $"Merhaba,\n\n{company} ailesine katılmam için yaptığınız teklif için çok teşekkür ederim; gerçekten heyecan verici. " +
                "Kararımı sağlıklı verebilmek için birkaç gün süre rica ediyorum; en geç [tarih] tarihine kadar dönüş yapacağım.\n\nSaygılarımla."));
            list.Add(new("Başvuruyu geri çekme", $"{role} başvurum hakkında",
                $"Merhaba,\n\n{company} bünyesindeki {role} pozisyonu için ayırdığınız zamana teşekkür ederim. " +
                "Farklı bir fırsatla ilerlemeye karar verdiğim için başvurumu geri çekmek istiyorum. Yollarımızın ileride tekrar kesişmesini dilerim.\n\nSaygılarımla."));
        }
        else
        {
            list.Add(new("Follow-up", $"Following up on my application — {role}",
                $"Hello,\n\nI applied for the {role} position at {company}{(applied.Length > 0 ? " on " + applied : "")} and wanted to follow up. " +
                $"I'm still very interested and would love to hear where the process stands.{skillLine}\n\n" +
                "Happy to share anything else you need.\n\nBest regards"));
            list.Add(new("Thank-you after interview", $"Thank you — {role} interview",
                $"Hello,\n\nThank you for taking the time to speak with me today. I enjoyed learning more about the team at {company} and the {role} role." +
                $"{skillLine}\n\nI look forward to hearing about the next steps.\n\nBest regards"));
            list.Add(new("Reply to offer (ask for time)", $"{role} offer",
                $"Hello,\n\nThank you so much for the offer to join {company} — I'm genuinely excited. " +
                "To make a considered decision, could I have a few days? I'll get back to you by [date].\n\nBest regards"));
            list.Add(new("Withdraw application", $"My application — {role}",
                $"Hello,\n\nThank you for your time and consideration for the {role} position at {company}. " +
                "I've decided to move forward with another opportunity, so I'd like to withdraw my application. I hope our paths cross again.\n\nBest regards"));
        }
        return list;
    }

    /// <summary>The draft that fits the next step, if any (index into <see cref="For"/>).</summary>
    public static int? IndexFor(NextKind kind) => kind switch
    {
        NextKind.FollowUp => 0, NextKind.ThankYou => 1, NextKind.RespondToOffer => 2, _ => null,
    };
}
