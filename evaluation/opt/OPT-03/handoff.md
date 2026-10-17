# OPT-03 kanıtı — meşale vertex ışığı + keşfedilmemiş sis altı dekor

2026-10-16 · Windows release, High/TAA (`postAa` JSON), Small seed 1001, `-visualbench` 60 s, GPU ≤ 65 °C kapılı, ABBA.
Taban `OPT-02` (master `903b9568`), aday `OPT-03`. `warmup` karara katılmadı.

## Değişiklik

- **R6:** `FogOfWarManager.UpdateDecorationVisibility` kayıtlı dekorun renderer'larını, karosu ya da komşusu ilk kez
  keşfedilene kadar kapalı tutar; keşifte açar ve bir daha kapatmaz. Maç başında 1.485 harita dekorundan 30'u açık;
  `revealAllMap` ile 1.485/1.485 geri açıldı (Play Mode).
- **R5:** `TorchLight` High ve altında `LightRenderMode.ForceVertex` (ek ForwardAdd geçişi yok), Very High/Ultra'da
  piksel ışığı. Tüm sahne shader'ları Standard aydınlatmalı surface shader, vertex ışığını destekliyor.
- Tanı: `VisualBenchmark -bench-disable pointlights` (yalnız `-visualbench`).

## Ölçüm (son tur, P50 / P95 ms)

| | Kare | GPU P95 | CPU ana P95 | Draw P50 |
|---|---|---|---|---|
| Taban 42 a / b | 8,01 / 10,08 · 8,06 / 10,10 | 7,61 · 7,63 | 6,42 · 6,45 | 2.297 |
| **Aday 42 a / b** | **7,61 / 9,18 · 7,62 / 9,19** | **7,09 · 7,11** | 6,58 · 6,51 | **2.043** |
| Taban 200 a / b | 17,69 / 21,26 · 17,57 / 21,03 | 13,51 · 13,58 | 20,36 · 20,07 | 9.932 · 9.909 |
| **Aday 200 a / b** | **16,40 / 19,69 · 16,46 / 19,99** | **11,75 · 11,73** | **19,48 · 19,52** | **8.957 · 8.954** |

200 birim kare P95 bu sabit benchmark'ta ilk kez ≤ 20 ms (19,69 / 19,99). Bu bir faz kabulü değil: gerçek maç,
iki istemci ve diğer zoom'lar ölçülmedi.

Ara tur ([`r6_only/`](r6_only/)): yalnız R6 → 42 birimde draw −170, GPU P50 −0,25 ms; 200'de draw −100. Aynı turda
nokta ışıkları tamamen kapalı üst sınır: 200 birimde draw −1.270, kare P95 18,95 ms. Ordu meşale menzilinde (TC'nin 7 m'si)
toplandığı için ek ışık geçişlerinin neredeyse tamamı birimlerden geliyordu.

Görsel: [meşale çevresi taban (sol) / aday (sağ)](torch_compare_base_left_cand_right.png). Meşale yanındaki duvarda turuncu
parlama biraz daha yumuşak; gündüz sahnesinde okunabilirlik değişmedi.
