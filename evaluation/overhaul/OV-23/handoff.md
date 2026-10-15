# OV-23 — İnsan netliği, orman örtüsü, AA A/B

2026-10-16 · `codex/ov23-unit-clarity` · temel: `master` PR #377 (ses/VFX) ve #378 (prosedürel yürüyüş) birleşmiş hâli. AI tooling'un OV-30/31 asset ve animasyonları korundu. 1080p High, Small/seed 1001, 42/200 birim, 10 s ısınma + 60 s Windows koşusu; her raporda `unfocusedSamples=0`.

## Karar ve değişiklik

- [İlk SMAA kare](smaa42.png) ve [ağaçsız tanı](no_trees42.png): birimlerin üzerine binen mavi siluetlerin nedeni dış/kenar kuşağındaki dekoratif ağaçlar. `WorldDecorator` dış kuşağın ilk 18 m'sine ağaç/iri taş koymuyor; oynanabilir kenarda üs/kaynak çevresi için dekor ağacı boşluğu genişletildi. [Son normal kare](final42.png), [8 m](final42_home_Clear_0.png), [normal](final42_home_Clear_1.png), [uzak](final42_home_Clear_2.png). [Merkez çevresi](final42_obelisk_Clear_1.png) kuşak dışındaki doğanın kaldığını gösterir. Oynanabilir kaynaklar, collider, pathfinding, fog ve `UnitSilhouette` kodu değişmedi.
- Polytope insan gövdesi ithal sert normaller kullanıyordu. Aynı birleşik mesh'te 60° altındaki köşe normalleri mevcut `SmoothNormals` ile yumuşatıldı; üçgen/vertex/renderer sayısı insan birimlerinde artmadı. İşçi çakışan köşelerindeki belirgin sert normal farkı 2866→1629, mızrakçı 5878→4291. [Önce yakın](final42_home_Clear_0.png) / [sonra yakın](smooth42_home_Clear_0.png). Metal, silah ve siluetin sert kenarları korundu; uzakta 15–20 piksellik birime doku artışı vaat edilmiyor.
- Okçunun el kemiğine bağlı yayı gövde `Combine` girişinden çıkarıldı; gövde tek mesh, yay iki ayrı parça: skinned renderer 8→3. Prefab mesh/rig poz doğrulaması tüm kliplerde/üç fazda geçti. [Son normal kare](smooth42.png).
- High varsayılan SMAA kaldı. [SMAA](smaa42.png) / [TAA](taa42.png) aynı 42 birim sahnesinde; P95 11,50 / 10,97 ms. Ekran boyu ve ağaç örtüsü baskın netlik sınırı olduğu için TAA'ya kalite değişimi yapılmadı. Bu kareler hareket izi kabulü değildir.

## Performans (P95 ms)

| Windows koşusu | Kare | CPU main | GPU | Kanıt |
|---|---:|---:|---:|---|
| Eski dekor, 42, SMAA | 11,50 | 7,80 | 10,64 | [JSON](smaa42.json) |
| Açıklık, 42 | 10,46 | 7,51 | 8,80 | [JSON](final42.json) |
| Açıklık + yumuşak gövdeler + okçu birleşimi, 42 | 10,16 | 7,07 | 8,95 | [JSON](smooth42.json) |
| Eski dekor, 200 kontrol | 24,69 | 22,63 | 18,27 | [JSON](base200.json) |
| Açıklık, 200 A/B ön/son | 24,81 / 23,89 | 23,65 / 22,76 | 16,46 / 16,44 | [ön](final200.json), [son](final200_repeat.json) |
| Açıklık + yumuşak gövdeler + okçu birleşimi, 200 tekrar | 22,18 / 21,95 | 21,26 / 20,81 | 15,93 / 16,06 | [ilk](smooth200.json), [tekrar](smooth200_repeat.json) |

Son adayda 42 P95 ≤16,67 ms; 200 P95 ≤20 ms henüz sağlanmadı. Smoothing ek üçgen getirmedi; okçu birleştirmesi yük altında CPU/draw maliyetini azalttı. Koşular arası fark tam bir donanım profiler izolasyonu değildir. `VisualBenchmark` yalnız tanı için `-bench-aa` seçimi ve rapora `postAa` alanı ekler; oyuncu ayarlarına yazmaz.

## Doğrulama ve sınır

- Unity 6000.6.0f1 derleme/konsol hata 0; Windows Standalone derlemesi başarılı. `UnitMeshBatching.VerifyPrefabs`, `ArtReadabilityChecks`, `TeamCueChecks`, `VisualBenchmarkChecks` PASS.
- Master audit Faz 6.1 dünya dekoru/görsel sunum maddesine görsel ve Windows solo kanıt eklendi. Gerçek maç, iki istemci, Medium/Large ve sahibin estetik kabulü `docs/ops/PENDING_VERIFICATION.md` içinde açık.
- OV-16 siluet/CPU yükü hâlâ 200 birim hedefinin önünde. KayKit/OV-31 yürüyüşü, OV-30 ses/VFX, at yüzü ve BOXOPHOBIC skybox bu görevde değiştirilmedi.
