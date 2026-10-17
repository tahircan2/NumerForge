# OV-32 — TAA sonrası MotionVectors geçişini kapat

2026-10-17 · `codex/ov32-motion-vectors` · temel `master` `bfa35a86` · Unity 6000.6.0f1, Built-in/PPv2.

## Kök neden ve değişiklik

PPv2 `PostProcessLayer.SetLegacyCameraFlags` her karede `Camera.depthTextureMode |= flags` yapıyor. Canlı Editor kamerada Ultra/TAA → High/SMAA geçişi öncesinde `cameraDepthFlags=Depth, MotionVectors`; sonrasında PPv2 ihtiyacı `Depth` olsa da kamera `Depth, MotionVectors` kaldı. Unity bu bayrakla ek hareket vektörü geçişi çiziyor. `QualityAntiAliasing.Apply` TAA'dan çıkarken bir kere, render sonrasında PPv2'nin güncel `cameraDepthFlags` değerine bakıyor; MotionBlur hâlâ istiyorsa koruyor, istemiyorsa yalnız `MotionVectors` bitini temizliyor. Fog/Depth ve AO bayrakları korunuyor. Her kareye yeni tarama veya yeni varlık eklenmedi.

## Doğrulama

- Canlı geçiş: TAA → SMAA sonrası kamera `Depth`; SMAA → TAA sonrası tekrar `Depth, MotionVectors`. Kullanıcının başlangıç Ultra/TAA ayarı test sonunda geri yüklendi.
- Global post-process profilinin yalnız Play Mode kopyasına MotionBlur eklenerek TAA → SMAA denendi: PPv2 ve kamera `Depth, MotionVectors` bıraktı. Kopya kaldırıldı, kaynak profil değişmedi.
- Small/seed 1001, 200 birim, High/SMAA Editor Frame Debugger: temiz `Depth` **8.359** olay / MotionVectors 0; bilerek eski bit bırakılınca **8.985** olay / MotionVectors 626. Bu Editor çizim olaylarıdır; release kare süresi değildir.
- Aynı durdurulmuş sahnede 512×512 render kıyası: eski bit açık/kapalı 133.986 pikselde yalnız en çok 2/255 kanal farkı; aynı bit ile iki ardışık kontrol render'ı 134.921 pikselde yine en çok 2/255. Fark, ardışık render gürültüsü sınırındadır; gözle görünür iyileşme veya bozulma iddia edilmiyor.
- `VisualBenchmarkChecks.Run` PASS; Unity derleme/konsol 0 hata. Windows release build başarılı (293 MB, 16,2 s); mevcut isteğe bağlı Pipeline config uyarısı var.

## Açık kabul

Firefox yükü sürerken sabit 42/200 release FPS A/B yapılmadı; bu değişiklik zaten yalnız ayar geçişinde çalışır, normal `-visualbench` koşusu onu tetiklemez. Gerçek maçta kalite menüsünden geçiş, farklı zoom/hava ve iki istemci kullanıcı senaryosu `docs/ops/PENDING_VERIFICATION.md` içinde açık. Master audit Faz 6.1 görsel sunumu için yeni kabul işaretlenmedi; bu görev seçimi/örtüyü değiştirmiyor.
