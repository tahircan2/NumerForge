# OV-36 — WorldDecorator tekilini yeniden bul

2026-10-17 · `codex/ov36-world-decorator-instance` · temel `master` `f2a70a95` · Unity 6000.6.0f1.

## Değişiklik

`WorldDecorator.Instance`, statik alan null olduğunda sahnedeki etkin bileşeni bir kez yeniden buluyor. `MapLifecycleManager.Instance` ile aynı örüntü. Alan doluyken ek sahne araması yok. Bu, Editor domain yenilenmesi sonrasında bileşen dururken `Instance?.DecorateGround` çağrısının sessizce atlanmasını engelliyor.

## Doğrulama

- Canlı Play'de statik alan reflection ile sıfırlandı: `Instance` aynı etkin `WorldDecorator` bileşenini geri verdi.
- Alan tekrar sıfırlanıp normal `RTSNetworkManager.StartSoloMatch(false)` çağrıldı: maç `InGame`, `MapDecorations` mevcut, `RingTreeRenderer.Count=4017`. Elle `DecorateGround` çağrılmadı.
- Play kapalı ve bileşen yokken `Instance` null. Unity derleme/konsol hata 0; Windows build başarılı (293 MB, 10,1 s), mevcut isteğe bağlı Pipeline config uyarısı var.

## Açık kabul

İki istemci/10 dakikalık maç ve release build'de dekorun 42/200 birim görünümü doğrulanmadı. Editor'da statik alanın neden kaybolduğu izole edilmedi; bu düzeltme boş alanı onarıyor. Oyun karesi başına ek iş veya FPS kazanımı iddia edilmiyor. Master audit Faz 6.1 için yeni kabul işaretlenmedi.
