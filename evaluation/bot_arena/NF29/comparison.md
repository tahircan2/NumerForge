# NF-29 — İki yeni tohumda Easy/Hard gözlemi

Kaynak oyun dalı **67b6dcc8**, master **5a25fdc2** ayrı. Run `20261107T212016996`, Small_1v1, hipotez 0, normal üretim hızı, 8x, 25 dakika sınırı. Tohumlar eski metrics arşivinde bulunmuyordu. İki tohumda taraf değişimli dört maç; yeni katsayı/özellik uygulanmadı. Yerel QualitySettings farkı korunuyordu.

| Tohum | P1 / P2 | Oyun dakikası | Sonuç | Son çağ P1/P2 | Başarılı operasyon P1/P2 |
|---|---|---:|---|---|---:|
| 29081 | Easy / Hard | 14,30 | P2 Hard — gerçek Kanıt zaferi | I / II | 0 / 0 |
| 29081 | Hard / Easy | 25,00 | Süre sınırı; puan P1 Hard | II / II | 31 / 0 |
| 29082 | Easy / Hard | 18,56 | P2 Hard — gerçek Kanıt zaferi | I / III | 0 / 7 |
| 29082 | Hard / Easy | 23,76 | P1 Hard — gerçek normal zafer | II / I | 26 / 0 |

Hard üç gerçek zafer aldı; dördüncü maç tamamlanmadı, puanla seçildi. Bu sonuç dört gerçek Hard galibiyeti diye sayılmaz. Üç doğal bitişin medyanı 18,56 dakika; süre sınırına takılan maçı dahil ederek hesaplanan 21,16 dakika tasarım hedefinin kabul kanıtı değildir. Dört bot maçı, 8x zaman ölçeği ve farklı zorluklar yeni/ara sıra RTS oyuncusunun 15–25 dakikalık deneyimini veya PvP dengesini kanıtlamaz. Aynı tohum tekrarları deterministik değildir.

## Desteklenen sonuçlar

- Hard her iki tarafta Çağ II'ye, bir P2 maçında Çağ III'e ulaştı. Easy de bir P2 maçında Çağ II'ye ulaştı. Doğal oyunda çağ yolunun iki taraf için çalışabildiğine güncel kanıt var; tüm koşullarda erişilebilirlik/uygun tempo kabulü değildir.
- P2 Hard ikinci tohumda 52 denemede 7 başarılı operasyon yaptı. Önceki sıfır kayıtlarından genel bir P2 operasyon/kimlik arızası çıkarılamaz. P1 Hard iki maçta 257/156 denemede 31/26 başarı; bu sayılar stratejik değer veya işlem başına net kazanç değildir.
- Kaynakta `CastOperation`, `proofUnits.Count > 0` iken savaş operasyonlarını atlar. Kanıt ile savaş operasyonu seçimi bir tasarım etkileşimidir; her sıfır kayıt hata değildir. Bu guard'ın belirli sıfır maçının tek nedeni olduğu canlı olarak doğrulanmadı. `CastTarget` yaş/hedef/menzil seçer, tam kaynak/cooldown/uygunluk ortak validator'da kalır; deneme sayısı taktik kalite başarısızlık oranı olarak kullanılamaz.
- İşçi boşta kalma oranı sekiz takım gözleminde yaklaşık %0,6–6,5. Asker maliyetini karşılayamama oranı yaklaşık %43–77. İkinci ölçüt üretici/nüfus/teknoloji/ulaşılabilir kaynakları kontrol etmez; gerçek üretim duraklaması veya ağır kıtlık yüzdesi değildir. Küresel yiyecek düğümü ölçümü de yerel erişimi kanıtlamaz. Kaynak katsayıları bu sayılara bakılarak değiştirilmedi.
- Dört maçta LLM direktif/fallback 0; yalnız mevcut Easy/Hard kural profilleri kullanıldı. Editor master mute ve maç içi AudioListener.volume=0 doğrulandı. Test ürün profili NumerForge AI Verification; gerçek kullanıcı profili kullanılmadı. Son Console sorgusunda 0 hata, Play kapalı, MainScene temiz, bot/dünya kayıtları ve kuyruk boş.

## Kalan sınır

İki tohum/küçük örneklem genel zorluk eğrisi, taraf adaleti veya operasyon gücü sağlamaz. Tek süre sınırı ve Hard'ın P1/P2 zafer türü farkı, daha geniş örneklemde takip edilmeli; map/kimlik arızası diye etiketlenmedi. Kanıt görevi varken tüm savaş operasyonlarının durması mevcut tercih; bu görevin sonucu bunun değiştirilmesini gerektirmez. İnsan solo/PvP, Normal ve diğer haritalar, 1x zaman ölçeği, gerçek model ve hafif kıtlık hedefi açık.

Ham dört satır metrics.jsonl/results.csv, hesaplar summary.json ve kaynak SHA-256 kayıtlarında. Eski üç arena dosyası başta temizdi; değişmeyen byte öneki ve yalnız bu koşuya ait dört ek satır doğrulandı. Tam güncel kopyalar scratch/nf29 altında hash eşliğiyle korunduktan sonra özgün dosyalar byte/HEAD eşliğiyle geri yüklendi; historical-preservation.json bunu kaydeder. Ses/ürün/seed/preset/hipotez/ortam ayarları eski değerlerine döndü. Genel master audit/faz veya oyun dengesi kapatılmadı.
