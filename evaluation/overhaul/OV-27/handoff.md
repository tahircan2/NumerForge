# OV-27 — aynı renderer üzerinde tek siluet maske alt ağı

2026-10-16. OV-26 `master` (`45c36c02`) üstünde Cavalry ve Siege prefablarının 8 çoklu materyal renderer'ına birleşik son alt ağ eklendi. Görünmez malzeme normal kamerada renk/derinlik yazmıyor; `UnitSilhouette` bu alt ağı bir kez işaretliyor ve kendi birimleri için bir kez örtü rengiyle çiziyor. Ek `SkinnedMeshRenderer` ya da kemik güncellemesi yok. Başka birim, fog, harita, ses, AI, gökyüzü değişmedi. Builder tekrar çalıştırıldığında maske katı ikinci kez eklenmiyor.

## Görsel ve yapısal doğrulama

- Diske dokunmayan mikro testte atın 4 klibi × 3 anı = 12 pozunda pişmiş 3.263 tepe birebir aynı. Atın 5→1, kuşatma gövdesinin 4→1 maske draw karşılaştırması 512×512'de **0 piksel farkı** verdi.
- Üretilmiş gerçek prefablarla Cavalry 2 renderer/24 poz, Siege 6 renderer/12 poz: normal kamera görüntüsünde **36 poz, 0 farklı piksel**. Tam üçgen birleşimi `VerifySilhouetteMasks` ile doğrulandı. `VerifyPrefabs`, `ArtReadabilityChecks`, `VisualBenchmarkChecks`, Unity derlemesi/konsol ve Windows build geçti; ekran görüntüleri gözle incelendi.
- Shader'da yalnız renksiz normal pass var (`ColorMask 0`, `ZWrite Off`); gölge/depth/motion pass veya stencil yazımı tanımlı değil. Bu geçişlerin gerçek sahne çıktısı ve ağaç/taş/bina örtüsü bütün zoomlarda ayrıca doğrulanmalı; kod incelemesini gerçek piksel testi diye sunmuyoruz.

## Windows release sonucu

Small seed 1001, 1920×1080 **High**/SMAA, D3D12, 200 FPS üst sınırı, VSync kapalı, sabit kamera, 5 sınıftan karma birlikler. İki 200 koşusu 60 s, Firefox baştan sona kapalı, `unfocusedSamples=0`, 200→200 birim ve ekran görüntüsü var. GPU sıcaklığı ilk koşuda 70→88 °C, ikincide 80→86 °C. [Önceki taban](../OV-26/handoff.md) 71/73→87 °C başlamıştı.

| Koşu | Kare P50/P95 ms | CPU ana P95 | GPU P95 | Draw P50/P95 |
|---|---:|---:|---:|---:|
| OV-26 taban A/B | 22,32/26,64 · 23,17/27,13 | 25,08 · 25,32 | 18,92 · 20,08 | 13.102/13.700 · 13.120/13.703 |
| [OV-27 A](candidate200_quiet_a.json) | 21,24/**24,84** | 21,44 | 20,11 | 12.257/12.840 |
| [OV-27 B](candidate200_quiet_b.json) | 21,02/**24,88** | 20,55 | 20,34 | 12.358/13.774 |

İki temiz tekrarda kare P95 tabana göre yaklaşık **1,8–2,3 ms** düşük; medyan draw sayısı yaklaşık **750–850** daha az. B'deki draw P95 sıçraması nedeniyle her karede sabit draw azalması iddia edilmiyor. GPU P95 tabana benzer sınırda ve ikinci deneme daha sıcak başladı; güçlü nedensel A/B için aynı oturumda karşılıklı build sıralaması yapılmadı. [42 birim High](candidate42_high.json) P95 **10,23 ms**; OV-23'ün 10,16 ms koşusuna yakın. [42 ekranı](candidate42_high.png), [200 A ekranı](candidate200_quiet_a.png), [200 B ekranı](candidate200_quiet_b.png); her koşunun aynı adlı telemetri CSV'si var.

Bir ilk 200 başlatması Firefox yüküyle D3D12 `swapchain present failed (887a0001)` nedeniyle ölçüm başlamadan çöktü; VRAM tükenmesi görünmedi. Bir sonraki koşu Firefox açık/odak kayıplıydı ve geçersiz sayıldı. İki temiz 200 tekrarında çökme olmadı. Bu olayın nedenini adaya veya Firefox'a kesin atfetmiyoruz.

## Karar

İlk görev kapısı tek adayla **≤20 ms** idi ve karşılanmadı. Tekrarlanan, düşük maliyetli kısmi kazanım ve sahibin somut optimizasyon isteği üzerine adayı koruyoruz; görev kabul cümlesi bu kararı açık gösterecek şekilde düzeltildi. **200 birim ≤20 ms faz hedefi açık.** Sonraki görev kalan yaklaşık 12 bin draw çağrısının ana kaynaklarını ayırıp daha büyük kazanç sağlamalı. Master audit Faz 6.1 seçim görselliği için maskenin normal görüntü/poz eşliği geçti; gerçek maç görsel kabulü açık. Tam audit faz kapanışında.
