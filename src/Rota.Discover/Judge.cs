using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;

namespace Rota.Discover;

public interface IJudge
{
    /// <summary>Reads a career page's text and returns the IT openings in it.</summary>
    Task<List<Lead>> ReadCareerPageAsync(string company, string url, string pageText, CancellationToken ct);

    /// <summary>Second opinion on unclear leads: sets AiSaysIt, AiNote and adjusts Score.</summary>
    Task ReviewAsync(List<Lead> leads, AvSettings s, CancellationToken ct);
}

/// <summary>Optional: Claude reads what the rules are unsure about. Only runs when the user turned it on and gave a key.</summary>
public sealed class ClaudeJudge(string apiKey, string model, AvSettings? settings = null) : IJudge
{
    private readonly AnthropicClient _client = new() { ApiKey = apiKey };
    public int Calls { get; private set; }
    public string LastError { get; private set; } = "";

    private string Role => settings is { IsIt: false }
        ? "Sen Türkiye'de iş arayan birinin asistanısın. Bu kişi şu işleri arıyor: " + string.Join(", ", settings.Wanted.Take(40)) + ". " +
          "Görevin: verilen metinlerde bu işlere uyan ilanları ayırt etmek; uymayanları ele. 'BT' alanını burada 'aranan iş' olarak anla. " +
          "Yalnız istenen JSON'u yaz, başka hiçbir şey yazma."
        : "Sen Türkiye'de iş arayan bir bilgisayar mühendisinin asistanısın. Görevin: verilen metinlerde bilgi işlem / yazılım / " +
          "bilgisayar mühendisliği / sistem-ağ / IT destek / ERP-SAP / veri gibi BT alanındaki iş ilanlarını ayırt etmek. " +
          "Makine bakım, elektrik, üretim, satış, muhasebe gibi işler BT değildir; 'bilgisayar kullanabilen' şartı da BT işi yapmaz. " +
          "Yalnız istenen JSON'u yaz, başka hiçbir şey yazma.";

    private async Task<string> AskAsync(string prompt, CancellationToken ct)
    {
        Calls++;
        try
        {
            var resp = await _client.Messages.Create(new MessageCreateParams
            {
                Model = model,
                MaxTokens = 4000,
                OutputConfig = new OutputConfig { Effort = Effort.Low },
                System = Role,
                Messages = [new UserMessageParam { Content = prompt }],
            }, ct);
            return string.Concat(resp.Content.Select(b => b.Value).OfType<TextBlock>().Select(t => t.Text));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LastError = Text.Cut(ex.Message, 160);
            return "";
        }
    }

    private static JsonElement? JsonOf(string reply)
    {
        var a = reply.IndexOf('{');
        var b = reply.LastIndexOf('}');
        if (a < 0 || b <= a) return null;
        try { using var d = JsonDocument.Parse(reply[a..(b + 1)]); return d.RootElement.Clone(); }
        catch (JsonException) { return null; }
    }

    public async Task<List<Lead>> ReadCareerPageAsync(string company, string url, string pageText, CancellationToken ct)
    {
        var prompt = $"""
            Şirket: {company}
            Sayfa: {url}
            Aşağıdaki kariyer/İK sayfası metninde şu an açık olan BT ilanlarını bul.
            Cevap biçimi: {"{"}"jobs":[{"{"}"title":"…","location":"…","why":"tek cümle"{"}"}]{"}"} — BT ilanı yoksa {"{"}"jobs":[]{"}"}.

            <sayfa>
            {Text.Cut(pageText, 9000)}
            </sayfa>
            """;
        var json = JsonOf(await AskAsync(prompt, ct));
        var list = new List<Lead>();
        if (json is not { } j || !j.TryGetProperty("jobs", out var jobs) || jobs.ValueKind != JsonValueKind.Array) return list;
        var now = DateTime.Now;
        foreach (var x in jobs.EnumerateArray())
        {
            var title = x.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
            if (title.Length < 3) continue;
            list.Add(new Lead
            {
                Id = Text.Hash(Text.NormalizeUrl(url) + "|" + Text.Fold(title)),
                Title = Text.Cut(title, 140), Company = company, Url = url, Source = "Şirket sitesi",
                Location = x.TryGetProperty("location", out var l) ? l.GetString() ?? "" : "",
                FirstSeen = now, LastSeen = now, Score = 70, Reasons = ["Claude okudu"], AiSaysIt = true,
                AiNote = x.TryGetProperty("why", out var w) ? w.GetString() ?? "" : "",
            });
        }
        return list;
    }

    public async Task ReviewAsync(List<Lead> leads, AvSettings s, CancellationToken ct)
    {
        foreach (var chunk in leads.Chunk(20))
        {
            var items = string.Join("\n", chunk.Select((l, i) => $"{i}. Başlık: {l.Title} | Şirket: {l.Company} | Yer: {l.Location} | Metin: {Text.Cut(Text.Squash(l.Snippet), 500)}"));
            var prompt = $"""
                Aşağıdaki ilanların her biri için BT (bilgi işlem/yazılım/bilgisayar mühendisliği) ilanı olup olmadığına karar ver.
                Cevap biçimi: {"{"}"items":[{"{"}"i":0,"it":true,"score":0-100,"why":"tek kısa cümle"{"}"}]{"}"}

                {items}
                """;
            if (JsonOf(await AskAsync(prompt, ct)) is not { } j || !j.TryGetProperty("items", out var arr) || arr.ValueKind != JsonValueKind.Array) continue;
            foreach (var x in arr.EnumerateArray())
            {
                if (!x.TryGetProperty("i", out var ie) || !ie.TryGetInt32(out var i) || i < 0 || i >= chunk.Length) continue;
                var lead = chunk[i];
                lead.AiSaysIt = x.TryGetProperty("it", out var it) && it.ValueKind == JsonValueKind.True;
                lead.AiNote = x.TryGetProperty("why", out var w) ? w.GetString() ?? "" : "";
                if (x.TryGetProperty("score", out var sc) && sc.TryGetInt32(out var score))
                    lead.Score = Math.Clamp(lead.AiSaysIt == true ? Math.Max(score, s.MinScore) : Math.Min(score, s.MinScore - 1), 0, 100);
            }
        }
    }
}
