using System.IO;
using System.Globalization;
using System.Text.Json;

namespace Rota.Discover;

/// <summary>The province the user searches in, as job boards spell it.</summary>
public sealed record Region(string Province, int Plate)
{
    /// <summary>"Kahramanmaraş" → "kahramanmaras", "Afyonkarahisar" → "afyonkarahisar": the form board URLs use.</summary>
    public string Slug => Text.Fold(Province).Trim().Replace(' ', '-');
}

public sealed record District(string Name, double Lat, double Lon);

public static class Regions
{
    /// <summary>All 81 provinces with their plate numbers (kariyer.net and others use the plate as city code).</summary>
    public static readonly (string Name, int Plate)[] Provinces =
    [
        ("Adana", 1), ("Adıyaman", 2), ("Afyonkarahisar", 3), ("Ağrı", 4), ("Amasya", 5), ("Ankara", 6), ("Antalya", 7), ("Artvin", 8),
        ("Aydın", 9), ("Balıkesir", 10), ("Bilecik", 11), ("Bingöl", 12), ("Bitlis", 13), ("Bolu", 14), ("Burdur", 15), ("Bursa", 16),
        ("Çanakkale", 17), ("Çankırı", 18), ("Çorum", 19), ("Denizli", 20), ("Diyarbakır", 21), ("Edirne", 22), ("Elazığ", 23), ("Erzincan", 24),
        ("Erzurum", 25), ("Eskişehir", 26), ("Gaziantep", 27), ("Giresun", 28), ("Gümüşhane", 29), ("Hakkari", 30), ("Hatay", 31), ("Isparta", 32),
        ("Mersin", 33), ("İstanbul", 34), ("İzmir", 35), ("Kars", 36), ("Kastamonu", 37), ("Kayseri", 38), ("Kırklareli", 39), ("Kırşehir", 40),
        ("Kocaeli", 41), ("Konya", 42), ("Kütahya", 43), ("Malatya", 44), ("Manisa", 45), ("Kahramanmaraş", 46), ("Mardin", 47), ("Muğla", 48),
        ("Muş", 49), ("Nevşehir", 50), ("Niğde", 51), ("Ordu", 52), ("Rize", 53), ("Sakarya", 54), ("Samsun", 55), ("Siirt", 56), ("Sinop", 57),
        ("Sivas", 58), ("Tekirdağ", 59), ("Tokat", 60), ("Trabzon", 61), ("Tunceli", 62), ("Şanlıurfa", 63), ("Uşak", 64), ("Van", 65),
        ("Yozgat", 66), ("Zonguldak", 67), ("Aksaray", 68), ("Bayburt", 69), ("Karaman", 70), ("Kırıkkale", 71), ("Batman", 72), ("Şırnak", 73),
        ("Bartın", 74), ("Ardahan", 75), ("Iğdır", 76), ("Yalova", 77), ("Karabük", 78), ("Kilis", 79), ("Osmaniye", 80), ("Düzce", 81),
    ];

    public static Region Of(AvSettings s) =>
        new(s.Province, Provinces.FirstOrDefault(p => p.Name == s.Province) is { Plate: > 0 } p ? p.Plate : s.Plate);

    /// <summary>
    /// The province's districts and centres from OpenStreetMap (the province's own centre comes first, named like the province).
    /// Empty when the map servers cannot be reached; the user can still type places and a centre by hand.
    /// </summary>
    /// <summary>Where fetched district lists are kept, so a province is asked from the map servers only once.</summary>
    public static string? CacheFolder { get; set; }

    private static Dictionary<string, List<District>>? _builtIn;

    /// <summary>The built-in district list of a province (its own centre first), or empty.</summary>
    public static List<District> BuiltIn(string province)
    {
        if (_builtIn is null)
        {
            using var st = typeof(Regions).Assembly.GetManifestResourceStream("Rota.Discover.districts.json");
            var raw = st is null ? null : JsonSerializer.Deserialize<Dictionary<string, List<JsonElement>>>(st);
            _builtIn = raw?.ToDictionary(kv => kv.Key, kv => kv.Value.Select(e => new District(e[0].GetString()!, e[1].GetDouble(), e[2].GetDouble())).ToList()) ?? [];
        }
        return _builtIn.TryGetValue(province, out var l) ? l : [];
    }

    public static async Task<List<District>> DistrictsAsync(string province, CancellationToken ct)
    {
        if (BuiltIn(province) is { Count: > 1 } known) return known;
        var file = CacheFolder is null ? null : Path.Combine(CacheFolder, "districts", Text.Fold(province).Replace(' ', '-') + ".json");
        if (file is not null && File.Exists(file))
            try { if (JsonSerializer.Deserialize<List<District>>(await File.ReadAllTextAsync(file, ct)) is { Count: > 0 } cached) return cached; }
            catch (JsonException) { }
        var list = await FetchDistrictsAsync(province, ct);
        if (file is not null && list.Count > 0)
            try { Directory.CreateDirectory(Path.GetDirectoryName(file)!); await File.WriteAllTextAsync(file, JsonSerializer.Serialize(list), CancellationToken.None); }
            catch (IOException) { }
        return list;
    }

    private static async Task<List<District>> FetchDistrictsAsync(string province, CancellationToken ct)
    {
        var q = $"""
            [out:json][timeout:60];
            area["name"="{province}"]["admin_level"="4"]["boundary"="administrative"]->.a;
            rel["name"="{province}"]["admin_level"="4"]["boundary"="administrative"];
            out center tags;
            rel(area.a)["admin_level"="6"]["boundary"="administrative"];
            out center tags;
            """;
        foreach (var server in Osm.ServerList)
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(70) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("Rota/0.3 (personal job search)");
                using var resp = await http.PostAsync(server, new FormUrlEncodedContent([new("data", q)]), ct);
                if (!resp.IsSuccessStatusCode) continue;
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
                var list = new List<District>();
                foreach (var e in doc.RootElement.GetProperty("elements").EnumerateArray())
                {
                    if (!e.TryGetProperty("tags", out var t) || !t.TryGetProperty("name", out var n) || !e.TryGetProperty("center", out var c)) continue;
                    var name = (n.GetString() ?? "").Replace(" İlçesi", "").Replace(" ilçesi", "");
                    if (name.Length == 0 || list.Any(d => d.Name == name)) continue;
                    list.Add(new District(name, c.GetProperty("lat").GetDouble(), c.GetProperty("lon").GetDouble()));
                }
                if (list.Count > 0) return list;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException && !ct.IsCancellationRequested) { }
        }
        return [];
    }

    /// <summary>Applies a chosen province and district (or the whole province) to the settings.</summary>
    public static void Apply(AvSettings s, string province, District centre, IEnumerable<District> districts, bool wholeProvince)
    {
        var changed = s.Province != province;
        s.Province = province;
        s.Plate = Provinces.FirstOrDefault(p => p.Name == province).Plate;
        s.HomeName = centre.Name;
        s.HomeLat = Math.Round(centre.Lat, 4);
        s.HomeLon = Math.Round(centre.Lon, 4);
        s.RadiusKm = wholeProvince ? 70 : 45;
        s.Places = [province, .. districts.Select(d => d.Name).Where(n => n != province).Distinct()];
        if (changed)
        {
            // Directory pages of the old region mean nothing in the new one; the user can add the new region's own.
            s.ZoneLists = [];
            s.DirectoryUrl = "";
            s.DirectoryName = "";
        }
    }

    public static string Inv(double d) => d.ToString(CultureInfo.InvariantCulture);
}
