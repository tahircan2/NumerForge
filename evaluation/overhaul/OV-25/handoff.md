# OV-25 — tek alt ağlı örtü vekili deneyi

2026-10-16. Unity 6000.6.0f1, Windows release, i5-11400H / RTX 3050 Ti Laptop, D3D12, 1920×1080 High/SMAA, Small seed 1001, sabit kamera, 10 s ısınma + 60 s hareketli karma ordu. Bütün raporlar 200 FPS üst sınırı, VSync kapalı ve `unfocusedSamples=0` ile alındı. Hedef 200 birim kare P95 ≤20 ms.

## Teknik ve görsel kanıt

Canlı Unity mikro deneyi, `forceRenderingOff=true` ile normal kameradan gizlenen renderer'ın `CommandBuffer.DrawRenderer` ile çizildiğini gösterdi. Tek kemikli vekil hareket eden kemiği izledi (`updateWhenOffscreen=false`). Gerçek at ağının beş alt ağını tek alt ağda birleştiren geçici örnek, 3263 tepe noktasının tamamında Idle/Walk/Run/Death kliplerinin üç evresinde aynı pişmiş pozları verdi (en büyük fark 0). Walk@0,37 maskesinde 128² çözünürlükte 1495 dolu pikselin hiçbiri değişmedi. At ve kuşatma prefablari için sekiz vekil ağ üretildi; özgün görünen ağ/malzeme/rig değiştirilmedi. `UnitMeshBatching.VerifyPrefabs`, `ArtReadabilityChecks`, Unity derlemesi ve Windows build geçti. [42 birim ev](proxy42_home_Clear_1.png) ve [obelisk örtüsü](proxy42_obelisk_Clear_1.png) görüntülerinde açık görsel hata görülmedi. [Yakın](proxy42_home_Clear_0.png), [normal](proxy42_home_Clear_1.png), [uzak](proxy42_home_Clear_2.png) ev kadrajları saklandı.

## Performans ve karar

| Koşu | Kare P50/P95/P99 ms | CPU ana P95 | GPU P95 | Bellek P95 MiB |
|---|---:|---:|---:|---:|
| Önceki temiz taban, OV-24 | 20,07 / 22,25 / 29,94 | 21,27 | 16,14 | 551,2 |
| Vekil, 42 birim | 9,48 / 10,56 / 11,99 | 7,26 | 9,05 | 475,9 |
| Vekil, 200 A | 32,44 / 43,41 / 65,12 | 40,78 | 17,95 | 574,5 |
| Vekil, 200 B | 31,76 / 40,74 / 46,26 | 40,65 | 18,74 | 567,6 |
| Vekil geri alındı, temiz build, 200 | 40,93 / 50,12 / 55,57 | 50,10 | 20,64 | 560,6 |

Ham raporlar aynı adlı JSON ve PNG dosyalarında. 42 birim son OV-23 tabanı 10,16 ms P95 idi; 0,40 ms fark tek koşuda anlamlı kabul edilmiyor. 200 birim iki vekil koşusu hedefi açıkça kaçırdı, ama ardından aynı kaynakla üretilen temiz build daha da yavaşladı. Bu yüzden **vekili nedensel regresyon diye nitelemiyoruz**; bilgisayar/ölçüm ortamı sabit kalmadı. Temiz koşu sonrasında GPU boşta bile 79–80 °C, P8/210 MHz ve yaklaşık 8 W idi; NVIDIA sayacı 27,9 s yazılım termal yavaşlatma kaydetmişti. Bu veri hangi koşuda/yığında yavaşlama olduğunu kanıtlamaz. CPU termal/arka plan yükü de ölçülmedi. Vekilin çizim çağrısı sayısını azaltırken ek skinned renderer maliyeti yaratması olası, ancak profiler kanıtı olmadan neden olarak yazılmıyor.

Hedef ≤20 ms ve kararlı karşılaştırma sağlanmadığı için sekiz vekil ağı, iki prefab değişikliği ve tüm runtime/builder kodu **geri alındı**. Geri yüklenen kaynakla `UnitMeshBatching.VerifyPrefabs`, `ArtReadabilityChecks`, Unity derlemesi ve Windows build geçti. Konsolda hata yok; mevcut isteğe bağlı Pipeline yapılandırması uyarısı var. Teslim edilen oyun görseli ve kodu birleşmiş OV-24 tabanı ile aynı. Windows `Builds/NumerForge.exe` temiz kaynakla yeniden üretildi.

## Açık doğrulama ve sonraki görev

Sabit sıcaklık/güç altında çapraz A/B ve CPU/GPU profiler marker'ları olmadan vekil yaklaşımına yeniden dönülmemeli. Önce 200 birim temiz tabanı aynı koşulda iki tekrar ve donanım telemetrisiyle sabitle; sonra `UnitSilhouette` pass maliyetini Unity Profiler/Frame Debugger ile ölç. Yalnız kanıtlanan baskın maliyet için yeni küçük görev aç. OV-25 için gerçek savaş, iki takım, fog, seçili/seçili değil ve 10 dakikalık iki istemci testi yapılmadı; aday bırakılmadığı için bunlar yeni çözümün kabul kapısında kalır. Audit Faz 6.1 seçim/görsel sunum sonucu değişmedi, 200 birim performans hedefi açık. Tam master audit faz kapanışında yapılacak.
