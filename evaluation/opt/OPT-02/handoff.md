# OPT-02 kanıtı — küçük ve harita dışı gölge verenler

2026-10-16 · Windows release, High/TAA (`postAa` JSON), Small seed 1001, `-visualbench` 60 s, GPU ≤ 65 °C kapılı, ABBA sırası.
Taban `OPT-01` (master `587caa22`), aday `OPT-02`. İlk `warmup` koşusu karara katılmadı.

## Değişiklik

`WorldDecorator.DropSmallShadows`: harita dekoru, kamp süsleri ve bina süs kümelerinde en büyük kenarı 1 m altındaki
renderer gölge vermez. Harita dışı halka kayaları koşulsuz gölgesiz (harita içi büyük kayalar korunur).

## Ölçüm

| | Kare P50 / P95 | GPU P95 | Draw P50 |
|---|---|---|---|
| Taban 42 a / b | 8,27 / 10,22 · 8,27 / 10,18 | 7,75 · 7,77 | 2.323 · 2.339 |
| Aday 42 a / b | 8,20 / 10,25 · 8,21 / 10,14 | 7,72 · 7,72 | 2.285 · 2.288 |
| Taban 200 a / b | 18,36 / 22,99 · 18,44 / 22,43 | 13,92 · 13,87 | 9.981 · 9.984 |
| Aday 200 a / b | 18,38 / 23,41 · 18,33 / 22,88 | 13,77 · 13,91 | 9.944 · 9.936 |

- Benchmark kamerası (ana üs) **nötr**: draw −40…−50, süreler gürültü içinde. Kapatılan gölge verenlerin çoğu bu
  görüşün gölge bölgesinde değil.
- Play Mode sayımı (seed 1001): dekor gölge vereni 1.053 → 267 (−%75); halka kayaları 156 → 0; ana bina süsleri 11 → 4.
- Dekor yoğun görüş (nehir kıyısı, High, Editor `Shadow Casters Count`): 342 → 236 (−%31). Taban, yalnız prefab adı
  eşleşen 165 renderer geri açılarak kuruldu; gerçek fark daha büyük olabilir.
- Görsel: [üs süsleri taban (sol) / aday (sağ)](props_compare_base_left_cand_right.png) ayırt edilemiyor.

Su (`LowPolyRiverWater`, `Transparent/Diffuse` yedeği) zaten gölge geçişi içermiyor; R12'nin su kısmı gereksizdi.
Arazi parçaları ve birim silahları değişmedi (silahlar Codex OV-28 birim kapsamı).
