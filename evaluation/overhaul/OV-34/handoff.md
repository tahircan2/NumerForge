# OV-34 — WorldLighting doku yaşam döngüsü

2026-10-17 · `codex/ov34-world-lighting-lifecycle` · temel `master` `8185a481` · Unity 6000.6.0f1.

## Değişiklik

`OnDisable` artık bulut dokusunu yok etmiyor; güneşten ayırıyor. `OnEnable` aynı dokuyu geri bağlıyor. `OnDestroy` doku belleğini serbest bırakıyor. Bu, kapatıp yeniden açılan bileşenin `LateUpdate` içinde yok edilmiş `Texture2D` yazmasını engelliyor. Ek kare başı işlem veya varlık yok.

## Doğrulama

- Unity script derlemesi hata 0.
- Canlı Play: `WorldLighting` ve hava sistemi mevcut. Etkin → devre dışı → etkin geçişinde 64×64 cookie korunup güneşten ayrıldı/yeniden bağlandı; `ShapeCookie(0.8)` yazımı geçti.
- Bu geçişte `MissingReferenceException` görülmedi. Play açılışında MCP/Editor kaynaklı `Release of invalid GC handle` ve `Curl error 52` görüldü; oyun koduyla ilişkileri kanıtlanmadı.
- Windows build başarılı (293 MB, 9,3 s); konsolda 0 build hatası, mevcut Pipeline config uyarısı var.

## Açık kabul

Bileşenin gerçek sahne yıkımı sonrasında GPU doku belleğinin Profiler ile boşalması ayrı ölçülmedi. Gerçek 10 dakikalık maç, iki istemci, farklı hava koşullarında bulut/güneş görünümü ve Editor dekor tekili kontrolü `PENDING_VERIFICATION.md` içinde açık. Bu düzeltme için FPS kazanımı iddia edilmiyor; master audit Faz 6.1 için yeni kabul işaretlenmedi.
