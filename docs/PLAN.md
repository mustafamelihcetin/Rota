# Rota — Ürün ve Mimari Plan

> Yerel çalışan, gizli, akıllı iş başvuru takipçisi. Windows, .NET 10 WPF.
> Kişisel veri hiçbir zaman repoya girmez; tüm veri `%LOCALAPPDATA%\Rota` altında durur.

## 1. Literatürden çıkanlar

| Bulgu | Kaynak türü | Rota'ya etkisi |
|---|---|---|
| Hedef koyma, beceri, öz-yeterlik ve sosyal destek içeren iş arama müdahaleleri işe girme olasılığını ~2,7 kat artırıyor (47 çalışma) | Hakemli meta-analiz (Liu, Huang & Wang, 2014) | Haftalık hedef, ilerleme ve küçük kazanımlar ürünün merkezinde olmalı |
| İşverenden ilk dönüşün ortanca süresi ~6–7 gün; İK'ların çoğu 1–2 hafta sonra takip mesajını uygun buluyor; 2 takip veya ~6 hafta sonra bırakmak öneriliyor | Anket ve sektör verisi (orta güven) | Takip motorunun varsayılan kuralları |
| En büyük şikâyet "dönüş gelmemesi"; çoğu kişi başvurusunun bir insana ulaştığından emin değil | Satıcı anketleri (düşük–orta güven) | "Sessiz" başvuruları görünür kılıp karar verdiren ekran |
| Çok sayıda özensiz başvuru daha az olumlu yanıt ve daha fazla stres ile ilişkilendiriliyor | Blog/satıcı verisi (düşük güven) | Nicelik değil nitelik: aşırı başvuruya yumuşak uyarı, uyum skoru |
| Rakiplerin akıllı özellikleri: e-postadan durum okuma, otomatik hatırlatma, CV uyarlama | Ürün sayfaları | Benzerleri yerel/isteğe bağlı olarak; bulut zorunlu değil |
| Kin, Resume Matcher, JobKit: yerel-öncelikli, isteğe bağlı Ollama | Açık kaynak projeler | Yapay zekâ varsayılan kapalı; açılırsa önce yerel model |
| Türkiye: Kariyer.net adaya kapsamlı bir takip ekranı sunmuyor; insanlar Excel/Sheets kullanıyor | Kariyer.net sayfaları | TR+EN arayüz, Kariyer.net ve LinkedIn ilanlarını tanıma |

## 2. Ürün ilkeleri

1. **Gizli ve yerel.** Ağ erişimi yalnız kullanıcı bir ilan bağlantısını açıkça getirdiğinde. Telemetri yok.
2. **Hızlı ekleme.** Bir bağlantı veya ilan metni yapıştırmak yeterli olmalı.
3. **Kararı sen ver, hatırlamayı Rota yapsın.** Uygulama ne zaman ne yapılacağını söyler, kendi başına bir şey göndermez.
4. **Nitelik > nicelik.** Ritim ve odak destekler, sayı yarışı yaptırmaz.
5. **Sakin arayüz.** Kestrel/Dusk/Hangar ailesiyle aynı dil: Mica, özel başlık çubuğu, kartlar, rozetler.

## 3. Özellikler

### Temel
- **Başvuru kaydı:** şirket, pozisyon, konum/uzaktan, kaynak (LinkedIn, Kariyer.net, referans, şirket sitesi…), bağlantı, tarihler, maaş aralığı, notlar, kişiler.
- **Aşamalar:** Kaydedildi → Başvuruldu → Görüşme → Teklif; yan çıkışlar: Olumsuz, Vazgeçildi, Sessiz. Her geçiş zaman damgalı geçmişe yazılır.
- **Görünümler:** Bugün · Pano (Kanban) · Liste · İstatistik.
- **Başvuru klasörü:** her başvuru için klasör; gönderilen CV sürümü, ön yazı ve belgeler; tek tuşla Word → PDF.
- **İlan arşivi:** ilan metni kaydedilir — ilan yayından kalkınca kaybolmaz, mülakat öncesi tekrar okunur.

### Akıllı
1. **Akıllı ekleme.** Bağlantı yapıştırınca sayfadaki schema.org `JobPosting` (JSON-LD) verisi okunur: şirket, pozisyon, konum, son tarih, çalışma şekli. Yoksa sayfa başlığı ve metinden kural tabanlı çıkarım. Yapay zekâ gerekmez.
2. **Takip motoru.** Her başvuruya bir "sonraki adım" ve tarihi atanır:
   - soğuk başvuru: 8. gün takip; referanslı: 5. gün
   - görüşmeden sonra: 2 iş günü içinde teşekkür, 7. gün takip
   - 2 takip veya 42 gün sessizlik → "Sessiz'e taşı?" önerisi
   - son başvuru tarihine 3/1 gün kala uyarı
   - **Kişisel öğrenme:** kendi yanıt sürelerinin ortancası birikince varsayılanlar ona göre kayar.
3. **Bugün ekranı.** Tüm hatırlatmalar tek sıralı listede: gecikmiş → bugün → bu hafta. Her satırda tek tık eylem (takip edildi, ertele, durumu değiştir).
4. **Uyum skoru.** CV ↔ ilan anahtar kelime kapsaması (yerel, TR/EN kök bulma ve eş anlamlılar). Eksik anahtar kelimeleri gösterir; hangi CV sürümüyle başvurulduğu kaydedilir.
5. **Tekrar uyarısı.** Aynı şirkete veya benzer pozisyona daha önce başvurulduysa ekleme anında gösterir (sonucu ile birlikte).
6. **Huni analitiği.** Aşamalar arası dönüşüm; kaynak ve CV sürümüne göre yanıt oranı ("referanslı başvurular 3 kat daha çok yanıt alıyor"); ortanca yanıt süresi; en çok elenilen aşama.
7. **Haftalık ritim.** Kullanıcının belirlediği haftalık nitelikli başvuru hedefi, seri ve küçük kazanımlar ("bu hafta 2 görüşme"). Bir günde çok fazla başvuru yapılırsa nazik bir uyarı.
8. **E-posta ile durum (isteğe bağlı).** `.eml`/Outlook mesajını karta sürükle → kurallar "mülakat daveti / ret / teklif" tespit eder, durum değişikliğini önerir. Gelen kutusuna erişim yok.
9. **Yapay zekâ yardımcısı (isteğe bağlı, varsayılan kapalı).** Ollama ile yerel model; açıkça izin verilirse bulut API. Ön yazı taslağı, CV uyarlama önerisi, mülakat hazırlık notları. Kişisel veri gönderilmeden önce önizlenir.

## 4. Mimari

```
src/Rota.Core      Modeller, aşama makinesi, takip kuralları, uyum skoru, JSON-LD çözücü, analitik — UI'sız, tamamen test edilir
src/Rota           WPF arayüz (Fluent, ThemeMode=System), depolama, dosya/Word işlemleri, bildirimler
tests/Rota.Tests   Yalnız uydurma örnek verilerle testler
```

- **Depolama:** tek JSON dosyası `%LOCALAPPDATA%\Rota\rota.json` (atomik yazma, 14 günlük günlük yedek; bu ölçek için SQLite gereksiz); belgeler `%LOCALAPPDATA%\Rota\files\<şirket-pozisyon>\`.
- **Yedek:** tek tık dışa aktarma (zip); otomatik günlük yerel yedek.
- **Bildirim:** Windows bildirimi; uygulama kapalıyken isteğe bağlı tepside çalışma.
- **Yerelleştirme:** EN/TR, Hangar'daki `T(en, tr)` deseni.
- **Eski uygulamadan taşıma:** `basvurular.json` içe aktarıcı (yalnız yerelde çalışır).

## 5. Gizlilik kuralları

- Repo: `.gitignore` belgeleri, veritabanlarını, fotoğrafları, ayarları ve logları engeller; her commit'ten önce kişisel veri taraması.
- Uygulama: ağ çağrısı yalnız kullanıcı eylemiyle; yapay zekâ ve e-posta özellikleri açıkça açılmadıkça çalışmaz.
- Testler ve ekran görüntüleri yalnız uydurma şirket/kişi adlarıyla.

## 6. Yol haritası

| Sürüm | İçerik |
|---|---|
| 0.1 | Tasarım iskeleti: başlık çubuğu, Bugün / Pano / Liste görünümleri, kart ve rozet dili, ikon, uydurma demo verisi |
| 0.2 | ✅ Hepsi 0.2.0'da: JSON kayıt, ilk açılış karşılaması + ayrı örnek mod, **akıllı ekleme** (bağlantı/metin → alanlar dolu), **ilan arşivi**, **tekrar uyarısı**, Bugün ekranındaki eylemlerin gerçekten çalışması (Tamam/Ertele/aşama değiştir), **takip mesajı taslağı** (TR/EN şablon, ilana göre doldurulmuş), eski veriden içe aktarma |
| 0.3 | ✅ **Uyum skoru** (CV ↔ ilan, eksik anahtar kelimeler), CV sürümleri, başvuru klasörleri + Word → PDF, Windows bildirimleri |
| 0.4 | ✅ **Kişisel öğrenme** (kendi yanıt sürelerine göre takip günleri), huni analitiği, "ne işe yarıyor" içgörüleri (kaynak/CV sürümü başına yanıt oranı), haftalık ritim |
| 0.5 | ✅ **Görüşme hazırlığı** (ilandan olası sorular, şirket notları, sorulacak sorular), teklif karşılaştırma |
| 0.6 | ✅ E-posta sürükle-bırak ile durum algılama |
| 0.7 | E-posta sürükle-bırak, isteğe bağlı yerel yapay zekâ |
| 1.0 | Cilalama, yedek, kurulum, Microsoft Store ("Rota – Job Tracker") |

## Kaynaklar

- Liu, Huang & Wang (2014), *Effectiveness of job search interventions: a meta-analytic review*, Psychological Bulletin 140(4) — https://www.semanticscholar.org/paper/Effectiveness-of-Job-Search-Interventions:-A-Review-Liu-Huang/a707b7443e6ed9888c1dc8d0a0814ac5c4c97e78
- https://careery.pro/blog/resume-applications/how-long-to-hear-back-from-job-application
- https://www.jobmason.ai/blog/how-to-follow-up-on-a-job-application
- https://simplify.jobs/blog/how-to-follow-up-on-a-job-application
- https://www.monster.com/career-advice/research/application-black-box-report
- https://www.jobshinobi.com/landing/job-tracking-app-with-email-automation
- https://www.gighq.ai/application-trackers/
- https://www.hnshowcase.com/post/47721649/i-got-tired-so-i-built-an-offline-desktop-job-tracker-resume
- https://github.com/srbhr/resume-matcher
- https://blog.theinterviewguys.com/why-some-job-seekers-need-10-apps-and-others-need-100/
- https://www.kariyer.net/yardim
