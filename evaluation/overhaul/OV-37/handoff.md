# OV-37 — Ultra/TAA kamera performansı

2026-10-17, Unity 6000.6.0f1 Windows/D3D12, RTX 3050 Ti Laptop 4 GB, i5-11400H. Small seed 1001, 1920×1080, 200 karışık birim, vsync kapalı, 200 FPS üst sınırı, 10 s ısınma + 10 s örnek, kamera yatay sinüs hareketi ve beş saniyede bir ordu emri. Her rapor `focused=true`, `unfocusedSamples=0`, ekran görüntüsü alınmış. Bu yoğun ordu tanısı gerçek maç değildir.

| Koşu | Kare P95 | CPU ana P95 | GPU P95 | Draw P50 |
|---|---:|---:|---:|---:|
| [Önce Ultra/TAA](pan_ultra_taa_200_1080p.json), dört kaskad, piksel meşale | 35,01 ms | 26,64 ms | 14,12 ms | 11.142 |
| [Yalnız vertex meşale](candidate_torch_vertex_ultra_taa_200_1080p.json), dört kaskad | 25,35 ms | 24,83 ms | 12,54 ms | 9.238 |
| [Vertex + iki kaskad deney](candidate_torch_vertex_2c_ultra_taa_200_1080p.json) | 22,00 ms | 21,99 ms | 12,21 ms | 8.746 |
| [Son yapılandırma A](final_ultra_taa_200_a.json) | 22,26 ms | 21,80 ms | 12,21 ms | 8.751 |
| [Son yapılandırma B](final_ultra_taa_200_b.json) | 28,99 ms | 29,00 ms | 11,80 ms | 8.816 |

Bağımsız kapatma tanısında [nokta ışıkları kapalı](pan_ultra_taa_200_1080p_no_pointlights.json) P95 25,02 ms, [birim gölgeleri kapalı](pan_ultra_taa_200_1080p_no_unitshadows.json) 24,97 ms idi. Bu iki görsel olarak kabul edilemez kapatma canlı oyuna alınmadı. Meşale vertex ışığı ve iki kaskad ekran görüntülerinde üs/ordu görünümü karşılaştırıldı; belirgin gölge kopması görülmedi. [Önce](pan_ultra_taa_200_1080p.png) ve [sonra](final_ultra_taa_200_a.png) kareleri farklı hava anı içerir; piksel eşliği kanıtı değildir.

| Kontrol | Önce P95 | Son P95 | Uygulanan AA |
|---|---:|---:|---|
| Ultra/SMAA, 200/1080p | [24,37](pan_ultra_smaa_200_1080p.json) | [23,00](final_ultra_smaa_200.json) | SMAA, MSAA 0 |
| High/SMAA, 200/1080p | [21,66](pan_high_smaa_200_1080p.json) | [21,04](final_high_smaa_200.json) | SMAA, MSAA 0 |
| Very High/Auto, 200/1080p | — | [24,95](final_veryhigh_auto_200.json) | MSAA 4, PP AA yok |
| Ultra/TAA, 42/720p | [9,56](pan_ultra_taa_42.json) | [8,84](final_ultra_taa_42_720p.json) | TAA, MSAA 0 |

`TorchLight` artık bütün seviyelerde vertex ışığı; Medium/High önce de böyleydi. Ultra kalite ayarında gölge kaskadı dört yerine iki; TAA ve diğer AA tercihleri zorla değiştirilmedi. `VisualBenchmark` yalnız `-visualbench` ile etkinleşen `-bench-pan` ve `-bench-cascades` tanısını kaydeder. Unity konsolu sıfır derleme hatası, Windows build başarılı (bir uyarı). 200 birim son tekrarlar arası CPU farkı nedeniyle sabit FPS veya 60 FPS kabulü verilmedi. Gerçek kamera kontrolü, uzun savaş, diğer haritalar/donanımlar, tüm kalite/AA kombinasyonları ve sahibin gölge/meşale görsel kabulü `PENDING_VERIFICATION.md` içinde açık.

Sınır ormanı sorununun nedeni OV-23'te eklenen `WorldDecorator` içindeki `d < 18f` elemesi. OV-37 ağaçları değiştirmedi; OV-38'de ayrı düzeltilecek.
