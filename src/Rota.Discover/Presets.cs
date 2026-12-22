namespace Rota.Discover;

/// <summary>A suggested group of jobs the user can tick in setup.</summary>
public sealed record JobGroup(string Title, string[] Jobs, bool OnByDefault);

/// <summary>
/// A field of work anyone can pick. "Doğrudan" jobs are ticked by default; "yakın işler" are what someone from the field
/// can also do, left for the user to choose. Map extras add the kinds of places that employ such people.
/// </summary>
public sealed record FieldPreset(string Id, string Title, JobGroup[] Groups, string[] MapExtras);

public static class Presets
{
    private static JobGroup Direct(params string[] jobs) => new("Doğrudan işler", jobs, true);
    private static JobGroup Near(params string[] jobs) => new("Bu alandan birinin yapabileceği diğer işler", jobs, false);

    /// <summary>The built-in IT rules (the original İlan Avı). Chosen alone, the richer built-in scoring is used.</summary>
    public static readonly FieldPreset It = new("bt", "Bilgi işlem / yazılım",
        [Direct("bilgi işlem", "yazılım", "yazılım geliştirici", "bilgisayar mühendisi", "IT uzmanı", "IT destek", "sistem yöneticisi", "network", "ERP", "veri analisti"),
         Near("teknik destek", "bilgisayar teknisyeni", "dijital dönüşüm", "web tasarım", "bilişim öğretmeni")],
        []);

    public static readonly FieldPreset[] All =
    [
        It,
        new("egitim", "Eğitim / öğretmenlik",
            [Direct("öğretmen", "branş öğretmeni", "sınıf öğretmeni", "okul öncesi öğretmeni", "kurs öğretmeni", "dershane öğretmeni", "etüt öğretmeni", "özel ders", "eğitmen"),
             Near("eğitim koordinatörü", "eğitim danışmanı", "rehber öğretmen", "akademik danışman", "öğrenci işleri", "eğitim uzmanı", "kütüphane", "müze görevlisi", "turist rehberi", "editör", "içerik yazarı", "çocuk gelişimi")],
            ["school", "kindergarten", "library", "language_school", "college", "museum", "educational_institution"]),
        new("saglik", "Sağlık",
            [Direct("hemşire", "ebe", "sağlık teknikeri", "laborant", "radyoloji teknikeri", "eczacı", "fizyoterapist", "diyetisyen", "psikolog", "doktor", "diş hekimi"),
             Near("hasta danışmanı", "tıbbi sekreter", "eczane teknisyeni", "sağlık turizmi", "medikal satış", "hasta bakıcı", "acil tıp teknisyeni")],
            ["pharmacy", "dentist", "doctors", "clinic", "hospital"]),
        new("muhendislik", "Mühendislik",
            [Direct("makine mühendisi", "elektrik mühendisi", "elektronik mühendisi", "endüstri mühendisi", "inşaat mühendisi", "kimya mühendisi", "gıda mühendisi", "tekstil mühendisi", "çevre mühendisi", "mekatronik mühendisi"),
             Near("üretim planlama", "kalite güvence", "proje mühendisi", "satın alma", "iş güvenliği uzmanı", "teknik satış", "ar-ge", "bakım şefi")],
            []),
        new("finans", "Muhasebe / finans",
            [Direct("muhasebe", "ön muhasebe", "muhasebe uzmanı", "mali müşavir", "finans uzmanı", "bütçe", "maliyet muhasebesi", "vergi"),
             Near("bankacılık", "sigorta", "satın alma", "fatura", "bordro", "insan kaynakları", "idari işler")],
            ["bank"]),
        new("satis", "Satış / pazarlama / müşteri",
            [Direct("satış temsilcisi", "satış danışmanı", "pazarlama uzmanı", "müşteri temsilcisi", "mağaza sorumlusu", "dış ticaret", "ihracat"),
             Near("çağrı merkezi", "halkla ilişkiler", "sosyal medya", "e-ticaret", "kasiyer", "reyon")],
            []),
        new("ofis", "Ofis / idari işler",
            [Direct("idari işler", "ofis personeli", "sekreter", "büro personeli", "yönetici asistanı", "resepsiyon", "veri giriş"),
             Near("insan kaynakları", "halkla ilişkiler", "arşiv", "dokümantasyon", "satın alma", "lojistik")],
            []),
        new("uretim", "Üretim / teknik",
            [Direct("operatör", "teknisyen", "tekniker", "elektrikçi", "bakım teknisyeni", "kaynakçı", "cnc", "kalite kontrol", "üretim elemanı"),
             Near("depo", "forklift", "vardiya amiri", "iş güvenliği", "montaj")],
            []),
        new("lojistik", "Lojistik / depo",
            [Direct("lojistik", "depo sorumlusu", "sevkiyat", "stok kontrol", "planlama", "gümrük", "dış ticaret"),
             Near("şoför", "kurye", "forklift", "satın alma")],
            []),
        new("turizm", "Turizm / otel / yiyecek",
            [Direct("otel", "resepsiyon", "kat hizmetleri", "aşçı", "garson", "barista", "turist rehberi", "rezervasyon"),
             Near("müşteri ilişkileri", "etkinlik", "satış", "seyahat acentesi")],
            ["hotel", "restaurant", "cafe"]),
        new("hukuk", "Hukuk",
            [Direct("avukat", "stajyer avukat", "hukuk müşaviri", "katip", "zabıt katibi", "icra"),
             Near("idari işler", "insan kaynakları", "sigorta", "danışman")],
            []),
        new("medya", "Medya / tasarım / kültür",
            [Direct("grafik tasarım", "editör", "muhabir", "içerik yazarı", "metin yazarı", "fotoğrafçı", "video", "sosyal medya"),
             Near("müze görevlisi", "kütüphane", "arşiv", "yayınevi", "turist rehberi", "etkinlik", "halkla ilişkiler")],
            ["library", "museum"]),
    ];

    public static FieldPreset Find(string id) => All.First(p => p.Id == id);
}
