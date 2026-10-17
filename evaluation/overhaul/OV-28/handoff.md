# OV-28 — birleşmiş optimizasyonlarla çizim bütçesi uzlaştırması

2026-10-17 · `codex/ov28-render-budget` · mevcut master `7bf54f9b`.

## Karar

OV-28'in eski dayanağı (`11e3cf3e`, OV-27) 200 birimde 24,84 (SMAA/144 FPS) ve 24,88 ms (FXAA/144 FPS) P95, ~12,3 bin medyan draw bildirdi; OV-26 SMAA/200 FPS tabanına göre milisaniye kazanımı kanıtlanmadı (OV-29 düzeltmesi). Görev devam ederken başka dalda, sahip isteğiyle [OPT-01](../../opt/OPT-01/handoff.md), [OPT-02](../../opt/OPT-02/handoff.md), [OPT-03](../../opt/OPT-03/handoff.md) ve OPT-04 birleşti. OPT-01, OV-28'in bulduğu 2.140 DepthNormals Editor olayının nedenini (global SAO) MSVO ile giderdi. OPT-03'ün odaklı iki High/TAA/200 FPS Windows release koşusu 200 birimde 19,69/19,99 ms P95, 8.957/8.954 medyan draw ve 11,75/11,73 ms GPU P95 verdi. OPT-04 sonrasında High/TAA 42 birim duman koşusu 9,30 ms P95 ve 2.043 medyan draw verdi. OPT-03'ün kendi taban/aday çiftleri aynı ayarlardaydı; OV-27 ile mutlak P95 farkı tek değişkenli A/B değildir. Bunlar sabit kamera/karma ordu tanısıdır; gerçek maç kabulü değildir.

Yeni master'da High/SMAA 200 birim Editor sahnesini açıp Frame Debugger ile 8.360 olayı saydım: ForwardOpaque 3.458, Shadow 2.032, UnitSilhouette 1.352, Depth 1.039, ForwardAlpha 333, diğer 146; DepthNormals 0. Özellikle birim gövdesi, kolları, kuşatma tekerleri ve silah alt parçaları kalan tekrarların kaynağı. Bu Editor olayı sayımı release draw sayısı veya milisaniye değildir.

Güncel build'de [odaklı 200 birim koşusu](current200_focused.json) High/SMAA, 200 FPS sınırı, 200→200 birim, 0 odak kaybıyla tamamlandı: kare P95 42,49 ms, CPU ana P95 42,11 ms, GPU P95 11,14 ms, medyan draw 7.665. Aynı anda Firefox 5 saniyede 6,80 CPU saniyesi kullandı (~1,36 çekirdek). Bu koşu OPT-03'ün sakin sistem koşularıyla karşılaştırılabilir bir A/B değildir; yüksek CPU süresinin tek nedenini Firefox diye kanıtlamaz. [Güncel ekran](current200_focused.png) normal sahneyi gösteriyor. İlk deneme pencere odağını kaybedip arka plan 30 FPS sınırına girdi, karar kanıtından çıkarıldı.

OV-28'de oyun kodu, prefab, malzeme veya kalite ayarı değiştirilmedi. Önceki kodu yeniden yazmak ve materyalleri kanıtsız birleştirmek gereksiz risk olacaktı. Sabit benchmark'ta ≤20 ms eşiği OPT-03 ile iki kez sağlandı; gerçek savaşta, diğer zoomlarda, iki istemcide ve uzun koşuda sağlandığı henüz gösterilmedi.

## Handoff ve kabul

- Master audit Faz 6.1 görsel/çevre sunumu için yeni kabul işaretlenmedi; mevcut ekran ve OPT görsel A/B'leri korunuyor.
- `docs/ops/PENDING_VERIFICATION.md` içine gerçek maç, iki istemci, zoom ve 10 dakika kaydı eklendi.
- Birim materyali/alt ağ azaltma ancak kaynakların rig, takım rengi, gölge ve siluet eşliği örnek pozlarda kanıtlandıktan sonra ayrı görevde denenmeli. Yeni görev önce mevcut 200 birim tabanını sakin sistemde veya gerçek maçta ölçmeli; mevcut 19,69/19,99 sonucunu farklı AA/odak koşusuyla doğrudan karşılaştırmamalı.
