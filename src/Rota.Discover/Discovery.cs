using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Rota.Discover;

/// <summary>Finds workplaces around home on OpenStreetMap (free, no key). Several public servers are tried in turn.</summary>
public static class Osm
{
    public static IReadOnlyList<string> ServerList => Servers;

    /// <summary>Map extras that are tagged as tourism (not amenity) on OpenStreetMap.</summary>
    private static readonly string[] TourismKinds = ["museum", "hotel"];

    private static readonly string[] Servers =
    [
        "https://overpass-api.de/api/interpreter",
        "https://overpass.kumi.systems/api/interpreter",
        "https://overpass.private.coffee/api/interpreter",
        "https://maps.mail.ru/osm/tools/overpass/api/interpreter",
    ];

    private static readonly HashSet<string> SkipAmenity =
    [
        "restaurant", "cafe", "fast_food", "bar", "pub", "pharmacy", "fuel", "bank", "atm", "place_of_worship", "school", "kindergarten",
        "parking", "post_office", "fire_station", "recycling", "police", "townhall", "marketplace", "car_wash", "doctors", "dentist",
        "veterinary", "bus_station", "toilets", "library", "community_centre", "ice_cream", "fountain", "shelter", "waste_disposal",
    ];

    private static readonly HashSet<string> SkipOffice =
        ["estate_agent", "insurance", "lawyer", "notary", "tax_advisor", "religion", "political_party", "travel_agent", "employment_agency", "architect"];

    public static string Query(double lat, double lon, int radiusKm, IReadOnlyCollection<string>? extras = null)
    {
        extras ??= [];
        var r = (radiusKm * 1000).ToString(CultureInfo.InvariantCulture);
        var c = $"{lat.ToString(CultureInfo.InvariantCulture)},{lon.ToString(CultureInfo.InvariantCulture)}";
        return $"""
            [out:json][timeout:120];
            (
              nwr(around:{r},{c})["name"]["man_made"="works"];
              nwr(around:{r},{c})["name"]["industrial"];
              nwr(around:{r},{c})["name"]["building"="industrial"];
              nwr(around:{r},{c})["name"]["office"];
              nwr(around:{r},{c})["name"]["company"];
              nwr(around:{r},{c})["name"]["amenity"~"^(hospital|clinic|university|college)$"];
              nwr(around:{r},{c})["name"]["healthcare"="hospital"];
              nwr(around:{r},{c})["name"]["website"]["shop"!~"."]["tourism"!~"."];
              nwr(around:{r},{c})["name"]["contact:website"]["shop"!~"."]["tourism"!~"."];
              {(extras.Count > 0 ? $"nwr(around:{r},{c})[\"name\"][\"amenity\"~\"^({string.Join("|", extras)})$\"];" : "")}
              {(extras.Intersect(TourismKinds).Any() ? $"nwr(around:{r},{c})[\"name\"][\"tourism\"~\"^({string.Join("|", extras.Intersect(TourismKinds))})$\"];" : "")}
              {(extras.Contains("educational_institution") ? $"nwr(around:{r},{c})[\"name\"][\"office\"=\"educational_institution\"];" : "")}
            );
            out center tags;
            """;
    }

    public static async Task<List<Employer>> FetchAsync(AvSettings s, Action<string> log, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(150) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Rota/0.3 (personal job search)");
        var q = Query(s.HomeLat, s.HomeLon, s.RadiusKm, s.MapExtras);
        Exception? last = null;
        foreach (var server in Servers)
        {
            try
            {
                log($"Harita verisi isteniyor ({new Uri(server).Host})…");
                using var resp = await http.PostAsync(server, new FormUrlEncodedContent([new("data", q)]), ct);
                if (!resp.IsSuccessStatusCode) { last = new HttpRequestException($"HTTP {(int)resp.StatusCode}"); continue; }
                var json = await resp.Content.ReadAsStringAsync(ct);
                return Parse(json, s);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException && !ct.IsCancellationRequested) { last = ex; }
        }
        throw new InvalidOperationException("Harita sunucularına ulaşılamadı: " + last?.Message, last);
    }

    public static List<Employer> Parse(string json, AvSettings s)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<Employer>();
        var seenNames = new HashSet<string>();
        foreach (var e in doc.RootElement.GetProperty("elements").EnumerateArray())
        {
            if (!e.TryGetProperty("tags", out var tags)) continue;
            string Tag(string k) => tags.TryGetProperty(k, out var v) ? v.GetString() ?? "" : "";
            var name = Tag("name");
            if (name.Length < 3) continue;
            var amenity = Tag("amenity");
            var office = Tag("office");
            var wantedAmenity = amenity.Length > 0 && s.MapExtras.Contains(amenity);
            var museum = TourismKinds.Contains(Tag("tourism")) && s.MapExtras.Contains(Tag("tourism"));
            if (amenity.Length > 0 && !wantedAmenity && (SkipAmenity.Contains(amenity) || amenity is not ("hospital" or "clinic" or "university" or "college" or "research_institute"))) continue;
            if (!museum && new[] { "highway", "public_transport", "railway", "leisure", "sport", "historic", "tourism", "shop", "place", "natural", "club", "boundary", "route", "aeroway" }.Any(k => Tag(k).Length > 0)) continue;
            if (office.Length > 0 && SkipOffice.Contains(office)) continue;
            if (Tag("landuse") is "residential" or "farmyard" or "farmland" or "quarry" || Tag("disused") == "yes") continue;

            double lat = 0, lon = 0;
            if (e.TryGetProperty("lat", out var la)) { lat = la.GetDouble(); lon = e.GetProperty("lon").GetDouble(); }
            else if (e.TryGetProperty("center", out var cen)) { lat = cen.GetProperty("lat").GetDouble(); lon = cen.GetProperty("lon").GetDouble(); }

            var kind = amenity is "hospital" or "clinic" || Tag("healthcare") == "hospital" ? EmployerKind.Hospital
                : amenity is "university" or "college" or "school" or "kindergarten" or "language_school" ? EmployerKind.University
                : Tag("man_made") == "works" || Tag("industrial").Length > 0 || Tag("building") == "industrial" ? EmployerKind.Factory
                : office.Length > 0 || Tag("company").Length > 0 ? EmployerKind.Office : EmployerKind.Other;

            // Same factory mapped as building + area + point: keep one per name.
            var key = Text.Fold(name).Trim();
            if (!seenNames.Add(key)) continue;

            var site = Tag("website");
            if (site.Length == 0) site = Tag("contact:website");
            if (site.Length == 0) site = Tag("url");
            if (site.Length > 0 && !site.StartsWith("http", StringComparison.OrdinalIgnoreCase)) site = "http://" + site;
            if (Uri.TryCreate(site, UriKind.Absolute, out var su)) site = $"{su.Scheme}://{su.Host}/"; else site = "";

            list.Add(new Employer
            {
                Id = $"osm:{e.GetProperty("type").GetString()}/{e.GetProperty("id").GetInt64()}",
                Name = name, Kind = kind, Lat = lat, Lon = lon,
                DistanceKm = Math.Round(Text.DistanceKm(s.HomeLat, s.HomeLon, lat, lon), 1),
                Website = site, WebsiteFrom = site.Length > 0 ? "Harita" : "",
            });
        }
        return list;
    }
}

/// <summary>Finds a company's own website by name with a search engine, and only accepts a domain that carries the name.</summary>
public static partial class SiteFinder
{
    private static readonly string[] NotCompanySites =
    [
        "facebook.", "instagram.", "linkedin.", "twitter.", "x.com", "youtube.", "wikipedia.", "wikimapia.", "google.", "bing.",
        "kariyer.net", "secretcv.", "eleman.net", "isbul.net", "yenibiris.", "indeed.", "glassdoor.", "emis.com", "dnb.com",
        "bulurum.", "firmasec.", "firmarehberi", "rehber", "yellowpages", "sahibinden.", "tripadvisor.", "foursquare.",
        "hurriyet.", "milliyet.", "sabah.", "haber", "gazete", "mynet.", "trendyol.", "hepsiburada.", "n11.", "ticaretsicil",
        "opencorporates", "zoominfo", "apollo.io", "rocketreach", "kompass", "europages", "made-in-china", "alibaba.", "tobb.org.tr",
        "osb.", "osbuk.", "sanayisitesi", "yelp.", "waze.", "openstreetmap.", "mapcarta", "cylex", "tr.kompass", "infobel", "firmalar",
        "isyerleri", "turkiye-firmalari", "neredekal", "evrimagaci", "sikayetvar", "eksisozluk",
        // Domain sellers and parking pages: a name for sale, not the firm (their own "careers" page is theirs).
        "brandbucket.", "sedo.", "dan.com", "afternic.", "hugedomains.", "godaddy.", "squadhelp.", "atom.com", "parkingcrew.", "bodis.",
    ];

    private static readonly HashSet<string> Generic =
    [
        "sanayi", "ticaret", "tekstil", "anonim", "sirketi", "limited", "ltd", "sti", "san", "tic", "a.s", "as", "ve", "fabrika", "fabrikasi",
        "fabrikalari", "subesi", "sube", "osb", "organize", "bolge", "isletme",
        "isletmesi", "ins", "insaat", "gida", "boya", "kimya", "plastik", "metal", "makine", "turkiye", "turk", "grup", "group", "holding",
        "uretim", "tesisi", "tesisleri", "the", "and", "devlet", "hastanesi", "hastane", "ozel", "egitim", "arastirma", "merkezi",
    ];

    public static bool LooksLikeDirectory(string url) => NotCompanySites.Any(b => Text.Host(url).Contains(b));

    /// <summary>The user's place names: in a company name they say where it is, not who it is (set from the settings).</summary>
    public static HashSet<string> PlaceWords { get; set; } = [];

    /// <summary>Distinctive words of a company name (no "Sanayi", "Tekstil", place names…), folded.</summary>
    public static List<string> NameTokens(string name) =>
        Text.Fold(name).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(t => t.Length >= 3 && !Generic.Contains(t) && !PlaceWords.Contains(t)).Distinct().ToList();

    /// <summary>True when the domain carries a distinctive word of the name, or the initials ("ABC Tekstil" → abc).</summary>
    public static bool DomainMatches(string name, string url)
    {
        var d = Text.Fold(Text.Domain(url)).Replace(" ", "").Replace("-", "");
        var tokens = NameTokens(name);
        if (tokens.Count == 0) return false;
        if (tokens.Any(t => t.Length >= 4 && d.Contains(t.Replace(".", "")))) return true;
        var initials = string.Concat(Text.Fold(name).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w[0]));
        return tokens.Any(t => t.Length == 3 && d.StartsWith(t)) || (initials.Length >= 3 && d.StartsWith(initials[..Math.Min(4, initials.Length)]));
    }

    /// <summary>Thrown when the search engine stops answering (rate limit, bot check): the rest waits for the next sweep.</summary>
    public sealed class SearchBlockedException(string why) : Exception(why);

    public static async Task<string?> FindAsync(IFetcher fetcher, string name, string area, CancellationToken ct)
    {
        if (NameTokens(name).Count == 0) return null;
        var q = WebUtility.UrlEncode($"{name} {area}");
        var page = await fetcher.GetAsync($"https://html.duckduckgo.com/html/?q={q}", ct);
        // A real answer always has the results markup (even "no results" has it); anything else is a block.
        if (!page.Ok || !(page.Html.Contains("result__") || page.Html.Contains("no-results")))
            throw new SearchBlockedException(page.Ok ? "arama motoru yanıt vermedi" : page.Error);
        foreach (var url in ResultUrls(page.Html).Take(6))
        {
            if (LooksLikeDirectory(url) || !DomainMatches(name, url)) continue;
            var u = new Uri(url);
            return $"{u.Scheme}://{u.Host}/";
        }
        return null;
    }

    public static IEnumerable<string> ResultUrls(string ddgHtml)
    {
        foreach (Match m in DdgResult().Matches(ddgHtml))
        {
            var raw = WebUtility.HtmlDecode(m.Groups[1].Value);
            var i = raw.IndexOf("uddg=", StringComparison.Ordinal);
            if (i >= 0)
            {
                var enc = raw[(i + 5)..];
                var amp = enc.IndexOf('&');
                raw = WebUtility.UrlDecode(amp >= 0 ? enc[..amp] : enc);
            }
            if (raw.StartsWith("http")) yield return raw;
        }
    }

    [GeneratedRegex(@"class=""result__a""\s+href=""([^""]+)""")] private static partial Regex DdgResult();
}
