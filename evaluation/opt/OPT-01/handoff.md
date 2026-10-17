# OPT-01 kanıtı — AO modu MSVO + zoom'a bağlı gölge mesafesi

2026-10-16 · Windows release, Unity 6000.6.0f1, D3D12, RTX 3050 Ti Laptop, 1920×1080 pencere, High/TAA (`postAa` JSON), Small seed 1001,
`-visualbench` 10 s ısınma + 60 s. Build'ler aynı oturumda: `OPT-Base` (master `a348bc7a`), `OPT-01-R2` (yalnız gölge
mesafesi, AO SAO), `OPT-01` (MSVO + gölge mesafesi). Her koşu GPU ≤ 65 °C'ye inince başladı; odak kaybı 0.

## Sonuç (P50 / P95, ms)

| Koşu | Kare | GPU | CPU ana | Draw P50 |
|---|---|---|---|---|
| Taban 200 a / b | 20,16 / 23,62 · 20,06 / 23,27 | – / 15,95 · – / 15,85 | 22,70 · 22,61 (P95) | 12.222 · 12.238 |
| Yalnız R2 200 a / b | 19,98 / 23,80 · 19,99 / 23,36 | – / 15,68 · – / 15,70 | 22,72 · 22,62 | 12.006 · 12.009 |
| **OPT-01 200 a / b** | **18,77** / 24,23 · **18,75** / 23,61 | – / **13,80** · – / **13,84** | 22,26 · 22,23 | **9.971 · 9.994** |
| Taban 42 c / d / e | 9,12 / 11,07 · 9,17 / 11,06 · 9,20 / 10,99 | 8,75 · 8,87 · 8,84 (P95) | | 2.904 |
| Yalnız R2 42 c / d | 9,05 / 11,09 · 9,04 / 11,01 | 8,72 · 8,78 | | 2.888 |
| **OPT-01 42 c / d** | **8,33 / 10,12 · 8,38 / 10,05** | **7,82 · 7,87** | | **2.330** |

- R1 (MSVO) DepthNormals geçişini kaldırdı: draw −%18 (200) / −%20 (42), GPU P95 −2,1 ms (200) / −1,0 ms (42).
- R2 bu sabit benchmark kamerasında (20 m, High 100 m → ~86 m) nötr; kazancı Ultra'da (150 m) ve yakın zoom'da.
  Oyunda zoom 10 m'de mesafe 46 m'ye iniyor; kalite değişince yeni kademe tavan oluyor (Play Mode'da doğrulandı).
- 200 birim kare P95'i CPU ana iş parçacığı belirliyor (~22,5 ms); bu görev onu hedeflemedi. ≤20 ms faz hedefi açık.
- Her turun ilk koşusu (ör. `r2_42`, `cand42`, `round1_hot/`) GPU ısınma sapması gösterdi; `round1_hot` GPU 81 °C'de
  alındı, karar için kullanılmadı.
- Görsel: [taban (sol) / aday (sağ)](ao_compare_base_left_cand_right.png). MSVO temas gölgesi biraz daha yumuşak,
  okunabilirlik aynı. Tam kareler: `base42_e.png`, `cand42_d.png`, `base200_b.png`, `cand200_b.png`.

Yan bulgu: PPv2 `depthTextureMode |= flags` ile yalnız bayrak ekliyor; oturumda Ultra/TAA'dan başka kademeye geçilirse
MotionVectors geçişi oturum sonuna kadar kalıyor.
