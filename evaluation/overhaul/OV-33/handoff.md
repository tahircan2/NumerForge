# OV-33 — GameSettings açılış hatası

2026-10-17 · `codex/ov33-settings-initialization` · temel `master` `daca3c1f` · Unity 6000.6.0f1.

## Kök neden ve düzeltme

`CommandBindingsPanel` alan başlatıcısı `GameSettings.CommandDefaults` okurken `GameSettings` statik alanları `QualitySettings.GetQualityLevel()` ve `vSyncCount` çağırıyordu. Unity bu çağrıyı MonoBehaviour alan başlatıcısı sırasında yasaklıyor. Başlangıç değerleri artık ilk gerekli okumada alınır; `Boot` ikisini de ilk `Apply` öncesinde yakalar. Kayıtlı PlayerPrefs ve varsayılan ayar davranışı korunur. Oyun karesi başına yeni iş eklenmedi.

## Doğrulama

- Unity script refresh ve derleme: hata 0. `GameSettings.CommandDefaults.Length=18`, kalite ve VSync erişimi başarılı.
- PlayerPrefs `set.quality`/`set.vsync` geçici kaldırılıp statik varsayılanlar sıfırlanan self-check: proje kalite/VSync değeriyle eşleşti; özgün tercihler geri yüklendi.
- Temiz konsoldan Play/solo başlangıç: `GetQualityLevel is not allowed` tekrar etmedi. `InputComfortChecks.Run()` PASS; komut bağları dahil.
- Windows build başarılı: 293 MB. Yalnız mevcut isteğe bağlı Pipeline config uyarısı görüldü.
- Testin `ProjectSettings/QualitySettings.asset` üzerinde yarattığı değişiklik geri alındı; kaynak kalite ayarı commit'e girmiyor.

## Açık kabul

`InputComfortChecks` sonrası `WorldLighting.ShapeCookie` içinde yok edilmiş `Texture2D` için `MissingReferenceException` görüldü. Bu ayrı yaşam döngüsü hatası için sonraki görev gerekir. Editor Play denemesinde `WorldDecorator` bileşeni bulunmasına rağmen `WorldDecorator.Instance` null, dolayısıyla `RingTreeRenderer` oluşmadı; koşulun release oyunda da olup olmadığı kanıtlanmadı. Her ikisi `PENDING_VERIFICATION.md` içinde açık. Gerçek maç, iki istemci ve performans A/B yapılmadı; bu düzeltme için FPS kazanımı iddia edilmiyor. Master audit Faz 6.1 için yeni kabul işaretlenmedi.
