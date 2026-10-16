# OV-26 — 200 birim ölçüm ortamı ve kare maliyeti

2026-10-16. Small seed 1001, Windows release, D3D12, 1920×1080 High/SMAA, VSync kapalı, 200 FPS üst sınırı, sabit kamera, beş sınıf döngüsünde 200 Player1 birim, her 5 saniyede hareket. Yerel donanım i5-11400H / RTX 3050 Ti Laptop. Kare P95 hedefi ≤20 ms. Tablodaki 200 birim koşularının hepsinde `unfocusedSamples=0`, birim sayısı başta/sonda 200 ve ekran görüntüsü var. Bunlar gerçek savaş/ekonomi veya iki istemci maçı değildir.

## Karşılaştırılabilirlik

| Koşu | Süre | Firefox CPU çekirdeği | Kare P50/P95/P99 ms | CPU ana P95 | GPU P95 |
|---|---:|---:|---:|---:|---:|
| [İlk tanı](baseline200_30s.json) | 30 s | 1,39–1,97 | 41,63 / 57,10 / 74,17 | 56,31 | 18,93 |
| [Tarayıcı durmuş tanı](quiet200_30s.json) | 30 s | 0 | 22,16 / 26,41 / 38,40 | 24,97 | 18,26 |
| [Temiz taban A](quiet200_60s_a.json) | 60 s | 0 | 22,32 / 26,64 / 36,99 | 25,08 | 18,92 |
| [Temiz taban B](quiet200_60s_b.json) | 60 s | 0 | 23,17 / 27,13 / 30,83 | 25,32 | 20,08 |

[42 birimlik 10 s sayaç duman testi](marker42.json) tarayıcı yükü kontrol edilmeden yapıldı; 20,95 ms P95 sonucu ürün performans kabulü olarak kullanılmıyor.

Her koşunun aynı adlı `_telemetry.csv` dosyasında yaklaşık 6 saniyelik GPU sıcaklık/saat/güç ve Windows CPU performans/yük örnekleri var. İlk tanı GPU 77→87 °C, CPU performans sayacı yaklaşık %151→%123; tarayıcı durmuş A 71→87 °C, yaklaşık %151→%124; B 73→87 °C, yaklaşık %151→%129. Bu sayaç nominal frekansa göre Windows performans yüzdesidir, CPU sıcaklığı değildir. NVIDIA GPU hedef sıcaklığı 87 °C; GPU saatleri 1.9 GHz civarından koşu sonunda yaklaşık 1.2–1.4 GHz düzeyine indi. Firefox durunca büyük kare süresi farkı görüldü; ilk ve temiz tanı ayrı build ve başlangıç sıcaklıklarıyla yapıldığı için farkı yalnız Firefox'a nedensel olarak atfetmiyoruz. Önceki OV-24 22,25 ms tabanının sıcaklık/arka plan yükü kaydı yok, doğrudan A/B karşılaştırması sayılmaz. A/B temiz 60 s koşuları birbirine yakın, ancak GPU P95 18,92→20,08 ms kaydı; sürdürülen ısının etkisi ayrıca dikkate alınmalı.

## Release sayaçları

`VisualBenchmark` yalnız `-visualbench` açıldığında Unity 6'nın non-development Player'da erişilebilir yerleşik marker'larını örnekler. Eklenen metrikler kullanıcı maçında çalışmaz. 60 saniyelik temiz A/B P95 (ms, aksi belirtilmedikçe):

| Marker | A | B |
|---|---:|---:|
| `Update.ScriptRunBehaviourUpdate` | 6,65 | 6,78 |
| `PreLateUpdate.ScriptRunBehaviourLateUpdate` | 3,34 | 3,38 |
| `RenderLoop` | 8,61 | 8,82 |
| `FixedUpdate.PhysicsFixedUpdate` | 0,55 | 0,53 |
| `Standard Draw Calls Count` (adet P95) | 13.700 | 13.703 |

Bu marker'ların P95 değerleri aynı kareden alınmış zorunlu bir toplam değildir; birbirine ekleyip kare P95'i üretme. `Gfx.WaitForRenderThread`, GC/frame ve grafik belleği yerel release build'de örnek vermedi; kullanılabilir sıfır değeri diye yorumlanmadı. Kullanılamayan yeni `Gfx.WaitForRenderThread` sayacı son koddan çıkarıldı. `game-dev` CLI bu makinede bulunmadığından bunlar mühürlü run bundle değil, yerel Player JSON/CSV kayıtlarıdır. `VisualBenchmarkChecks`, Unity derlemesi/konsolu ve Windows build geçti. Konsolda hata yok, mevcut isteğe bağlı Pipeline yapılandırması uyarısı görüldü.

## Editor Profiler ve Frame Debugger

Editor Play Mode'da aynı Small/1001 haritasında 200 birim oluşturuldu; Editor kalite/ekran ve Profiler yükü release ile eşit değildir. CPU Profiler'da son 60 kareden seçilen marker'lar:

| Marker | P50 / P95 ms |
|---|---:|
| `UnitSilhouette.LateUpdate()` | 2,14 / 3,64 |
| Kamera içindeki `UnitSilhouette` komut tamponu | 4,74 / 6,36 |
| `FogOfWarManager.Update()` | 0,17 / 2,04 |
| `Camera.Render` | 15,85 / 20,61 |

Frame Debugger tek Editor karesinde 15.326 olay gösterdi; 2.532'si `Camera.Render/.../CommandBuffer.AfterForwardAlpha/UnitSilhouette` altında. Bu, OV-24'ün yaklaşık 2.560 siluet çizim çağrısı hesabını bağımsız olarak destekliyor. Editor değerleri **yer seçimi** içindir; release build'de olası ms kazancının ölçüsü değildir. Profiler/Frame Debugger kapatıldı, Play Mode sonlandırıldı ve önceki Profiler alan ayarları geri yüklendi.

## Karar ve sonraki hipotez

200 birim ≤20 ms kabulü başarısız. CPU ana iş parçacığı P95 ~25 ms, GPU P95 ~19–20 ms; iki tarafın da payı var. En somut azaltılabilir yinelenen iş, birim görünür materyal alt ağlarının siluet komut tamponunda tekrar çizilmesi. Sonraki dar görev, **mevcut skinned renderer üzerinde tek maske alt ağı** seçeneğini önce bir at/kuşatma örneğinde sınamalı: ek renderer/skin kopyası olmadan maskeye tek alt ağ çizilebilir mi, normal kamera/gölge/depth/motion geçişlerinde görünmez kalır mı, animasyon ve pikseller eşit mi? 200 birimde çizim olayı ve release P95 ölçülmeden toplu prefab üretimine geçilmemeli. OV-25'te ayrı vekil renderer yolu kabul edilmedi; onu varsayılan çözüm sayma. Eğer bu mikro kanıt başarısızsa aynı yol tekrarlanmamalı; görsel örtüyü koruyan başka tasarım ayrıca gerekçelendirilmeli.

Master audit Faz 6.1 seçim/görsel sunum kabulü bu ölçüm aracı değişikliğiyle değişmedi. Tam audit faz kapanışında. Gerçek 10 dakika savaş/ekonomi, iki takım/fog/seçim ve iki istemci, ayrıca sahip görsel kabulü açık.
