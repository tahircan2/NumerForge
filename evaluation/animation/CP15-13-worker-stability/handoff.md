# CP15-13 — Food/Wood havalanma ve titreme

2026-11-11. Taban `2471a426` (PR506 dahil); dal `codex/cp15-13-worker-work-stability`. Sahibin Food/Wood bildirimi için yeni dar görevdir; AI ve diğer animasyonlar kapsam dışıdır.

## Doğrulanmış neden

`Unit.Update` host yolunda `ApplyCollisionAvoidance` ardından zemin yüksekliği güncellenir. Kaynak collider'ı içinde `ClosestPoint` işçinin kendi konumunu döndürdüğünde yatay uzaklık0 olur. Fallback, kaynak pivotuna olan **3B** farkı normalize ediyordu. Pivot ile işçi yüksekliği farklıysa ayırma işlemi işçiyi yukarı/aşağı itiyordu; her karede zemin düzeltmesiyle yarışıp havalanma ve titreme üretiyordu.

Kontrollü gerçek Play sahnesinde, düz zemindeki işçi ile pivotu0,25 m aşağıdaki Wood collider'ı aynı XZ'de çakıştırıldı. Tek ayırma +0,45 m verdi;6 sn izleme kök yüksekliğini1,20569 m'ye, ardışık gözlem sıçramasını0,32028 m'ye çıkardı. Aynı hata Food için Edit Mode regresyonunda düzeltme öncesi yakalandı (`red-check.json`). Bu, sahibin tam maç konumu değil; aynı üretim yolunu kullanan kontrollü yeniden üretimdir.

## En küçük düzeltme

Fallback dahil ayırma vektörü normalize edilmeden önce Y sıfırlanır; yatay yön de0 ise mevcut ileri yön fallback'i kullanılır. Yükseklik yine terrain/bridge yolunda belirlenir. Ayırma uzaklığı, kaynak miktarı/hızı, WorkKind, Animator, klipler ve kazma değişmedi. Paylaşılan Unit yolu düzeltildi; worker'a ayrı bir geçici konum telafisi eklenmedi.

## Doğrulama

| Senaryo | Önce | Sonra |
|---|---|---|
|12 Food/Wood × pivot yüksekliği−0,25/0/+0,25 × XZ ofset0/0,3 durumu | Food örtüşmesinde Y değişimiyle başarısız |6 ayırma sonrası Y sabit, yatay güvenli mesafe korunuyor |
| Normal Food/Wood toplama→yük dolması→Idle,12 sn gerçek Play | Dünya kökü0 | Dünya kökü0; her ikisi10 kaynak taşıdı |
| Çakışan Wood,6 sn gerçek Play | Kök tepe1,20569 m; gözlem sıçraması0,32028 m | Kök/sıçrama0; kaynak dışına yatay ayrılma |
| Çakışan Food,6 sn gerçek Play | Edit regresyonu aynı hatayı yakaladı; önce Play Food örtüşme ölçümü yok | Kök/sıçrama0; yatay ayrılma,10 kaynak taşındı |
| Önceki `WorkerMotionChecks` | PR506 sonucu |121 tam gövde örneği,12 sn Animator döngüsü, çıkış, temas ve kazma yönü tekrar geçti |

Ham CSV ve özet `runtime-summary.json` içinde; PNG'ler gerçek sessiz Play fixture kareleridir. TownCenter olmayan bu fixture'da yük dolduktan sonra Idle'a geçiş normaldir; kaynak teslim/yeniden hasat döngüsü kabulü değildir. Gözlem Editor callback'iyle alındı; kayıt sayıları/FPS eşit değil, performans veya eşit kare aralıklı jitter kıyası yapılmaz. Yön testindeki45 cm itiş ve kökün artık yükselmemesi kök neden kanıtıdır.

Son C# derleme hata kaydı0. Console'da ayrıca bir `Curl error 52: Empty reply from server` görüldü; kaynağı doğrulanmadı ve animasyon C# hatası olarak yorumlanmadı. Console elle temizlenmedi. Yerel AI bileşeni fixture'da kapalı, bütçe0; model çağrısı/ücret yok. Editor ana sesi kapalı tutuldu. Sahne kaydedilmeden temiz MainScene'e dönüldü; geçici bütçe eski değerine alındı.

`preservation.json`:173 mevcut animasyon/controller/unit/alet asseti aynı;272 kullanıcı AN görseli aynı; kalite SHA-256 `5a7f2001180e8a57db8ff4a9db7c30f45ab9655ce7c210dc49a69809ce076817` aynı ve commit dışında. Yeni klip/lisans/varlık yok. İndirilenler ve PR506'daki kazma/Gather korunur.

## Açık kabul

Sahibin kendi maç konumu/sanat onayı, gerçek eğimli/kalabalık/köprülü harita, bina/dikilitaş ve diğer birimlerde doğal maç, Photon eşi ve yeni Windows derlemesi bu işte doğrulanmadı. Ortak Unit yolunun etkisi bu sınırlarla değerlendirilir. Master audit Demo2 worker gather ve envanter87 için dar yerel kanıt vardır; genel13/faz kapanışı yok. Ayrıntılar `docs/ops/PENDING_VERIFICATION.md` içinde.
