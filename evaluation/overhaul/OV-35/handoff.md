# OV-35 — Halka ağacı görünürlük/LOD önbelleği

2026-10-17 · `codex/ov35-ring-tree-cache` · temel `master` `c2b55f8d` · Unity 6000.6.0f1.

## Değişiklik

`RingTreeRenderer` kamera görünüm/projeksiyon matrisi, FOV, LOD bias veya ağaç kümesi değişmedikçe chunk/ağaç görünürlüğünü, LOD'u ve instancing matrislerini yeniden hesaplamıyor. Önceki matrisi koruyup `Graphics.RenderMeshInstanced` çağrılarını **her kare** yapıyor. Kamera hareketi/zoom veya kalite değişiminde liste yenileniyor. Yeni doku/model yok, render kalite ayarı değişmedi.

## Doğrulama

- Taze Play/solo oturumunda `WorldDecorator.Instance` dolu, `RingTreeRenderer.Count=4019`. Sonraki Editor derlemesinin ardından tekil null kaldığı bir oturumda maç dekoru oluşmadı; test için mevcut bileşenin `DecorateGround` yöntemi doğrudan çağrıldı ve 4017 ağaç kaydedildi. Bu Editor durumu release maç hatası diye yorumlanmıyor.
- Duraklatılmış Play'de özel frustum sentineli ile sabit kamerada seçimin atlandığı; kamera görünümü, projeksiyon, LOD bias ve ağaç eklemede tekrar yapıldığı doğrulandı.
- Merkez/kenar kamera konumları × 45/60/75° FOV olmak üzere altı durumda önbellek ve zorla yeniden hesaplama aynı part sayıları ve matris hash'lerini verdi. En geniş görünümde 2074 görünür matris karşılaştırıldı.
- Unity derleme/konsol hata 0. Windows build başarılı (293 MB); mevcut isteğe bağlı Pipeline config uyarısı var.

## Açık kabul

42/200 birim gerçek savaşta görsel kare, harita kenarı, kamera hareketi ve farklı kalite/harita kabulü; iki istemci ve 10 dakikalık maç yapılmadı. 200 birim release FPS A/B ölçülmedi; kazanım milisaniye olarak iddia edilmiyor. TAA projeksiyon jitter'ı her kare değişirse önbellek her kare yenilenir; doğruluk korunur, statik kamera tasarrufu olmaz. Editor'da bazen kaybolan `WorldDecorator.Instance` ayrı inceleme gerektirir. Master audit Faz 6.1 için yeni kabul işaretlenmedi.
