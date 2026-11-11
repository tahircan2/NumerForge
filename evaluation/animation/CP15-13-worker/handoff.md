# CP15-13 — Worker hasat ve kazma

2026-11-11. Kaynak tabanı güncel master `73b4f13f`; dar görev dalı `codex/cp15-13-worker-motion`. Bu kayıt tam13'ün kapanışı değildir.09 ve AI işleri bu görevde değiştirilmedi.

## Dört indirme ve karar

| Klip | Süre | Karar |
|---|---:|---|
| Pull Plant | 4,733 sn | Mevcut çıplak elle Gather hareketi için seçildi. Kalça, diz, ayak ve omuz hareketi korunuyor. |
| Digging | 4,833 sn | Kürekle kazı hareketi; kazmayla altın çıkarmaya uygun değil. Oyuna bağlanmadı. |
| Pick Fruit | 8 sn | Yüksekteki meyveye uzanıyor; mevcut yere yakın genel hasada uygun değil. Bağlanmadı. |
| Plant A Plant | 7,55 sn | Ekim hareketi; mevcut hasat/çıkarma işinin anlamıyla örtüşmüyor. Bağlanmadı. |

Dört klip60 fps geçerli Humanoid olarak örneklenip kareleri incelendi. Görseller aynı isimli PNG'lerde; aday görsellerindeki balta önizleme prefabının sabit aksesuarıdır, runtime hasat tutuşu değildir. `Gather_final.png` gerçek Gather Animator durumu ve çıplak elleri, `Mine_final.png` gerçek Mine durumu ve düzeltilmiş kazma mesh'ini gösterir. Bunlar Edit Mode önizlemeleri; oyun maçı değildir.

## Kök neden ve değişiklik

- Kazma: runtime mevcut balta nesnesinin mesh'ini değiştiriyor. Başın eski yerel X ekseni salınıma çapraz kalıyordu. Yalnız kazma başı YZ darbe düzlemine alındı; sap, kavrama, Mine gövde/kol eğrileri ve GUID aynı. Aynı darbe fazında sivri uç yönünün dünya Y bileşeni +0,087 → −0,503; uç artık aşağı yöneliyor. Tüm salınım boyunca sabit dik durması amaçlanmıyor.
- Hasat: `ST_Worker_Gather.anim` GUID'i ve mevcut controller bağlantıları korundu. Yeni Humanoid eğrileri doğrudan kopyalandı; kaynak4,733 sn/60 fps temposu, tam gövde ve döngü korundu. Bir Contact olayı ellerin en aşağı olduğu2,13 sn'de. Gameplay kaynak toplama katsayısı/tick'i değiştirilmedi.
- İlk denenmiş genel HumanPose yeniden bake yolu, kaynak diz çöküşünün ayak bileğini kısıtlıyordu ve yeni eşlik kontrolünden geçmedi. Nihai çözüm kaynak eğrilerini korur; UnitStance ve diğer animasyon tarifleri değiştirilmedi.
- Mevcut WorkKind2 ortak Gather yoludur (tarla, meyve, dikilitaş). Yeni iş türü veya ekim mekaniği eklenmedi. Diğer animasyonlar ve gameplay kodu aynı.

## Teknik kanıt

- `WorkerMotionChecks.Run()`:121 örnekte kaynakla gövde/kalça ve tüm kas eğrisi eşliği; sonlu değerler, gövde hareketi, tek temas işareti; Animator üzerinden12 sn/ikiden fazla döngü ve hareket emriyle Gather'dan çıkış geçti. applyRootMotion kapalı, model kökü yerinde.
- Kazma mesh düzlemi ve gerçek Mine darbe pozunda aşağı yön kontrolü geçti. Geçerli Humanoid avatar,60 fps,4,733 sn doğrulandı.
- C# derleme hatası0; MainScene temiz, Play Mode'a girilmedi. Ses, ücretli servis ve model çağrısı yok.
-173 mevcut animasyon/controller/unit/alet asseti karşılaştırıldı: yalnız Gather klibi ve kazma mesh'i farklı; diğer171 byte olarak aynı. Mine/Chop/Build/Walk ve diğer birimlerin klipleri/prefabları korunur. `preservation.json` taban hashlerini taşır.
-272 kullanıcı AN görselinin tamamı eski hashleriyle aynı; kalite ayarı SHA-256 `5a7f2001180e8a57db8ff4a9db7c30f45ab9655ce7c210dc49a69809ce076817` korundu ve commit'e alınmadı. Downloads'taki dört orijinal dosya değişmedi.
- Ham kaynaklar repo dışındaki `_downloads/Mixamo_Worker_2026-11-11/` arşivinde. Yalnız seçilmiş Pull Plant FBX'i özel depoya kabul edildi. Adobe Mixamo FAQ lisansı ve tam hash roster: `source-receipt.json`, `docs/assets/LICENSES.md`. Yeni maliyet0.

## Kalan kabul

Sahibin sanat/doğallık kararı, gerçek kaynakla maç içi geçiş/temas, görünürlük/zoom/eğim ve Photon eşinde görsel kabul açık. Yeni Player, uzun maç, performans ve genel13 VFX/ses kabulü yapılmadı. Audit Demo2 worker gather bu Edit Mode kontrolüyle tam PASS sayılmadı; envanter87'nin yalnız dar yerel kısmı desteklendi. `docs/ops/PENDING_VERIFICATION.md` bu sınırları taşır. `game-dev` CLI bu makinede bulunmadığından vendor komutu çalıştırıldığı iddia edilmez.
