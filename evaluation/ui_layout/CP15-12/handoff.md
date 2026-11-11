# CP15-12 — Kudret, arayüz ve kontroller

2026-11-11. Yerel uygulama/doğrulama teslimi; **12. adımın tam insan/cihaz/ağ kabulü değildir**. Taban `10907042`; PR [509](https://github.com/tahircan2/NumerForge/pull/509). Kontrol kaynakları ve korunmuş dosyalar `source-receipt.json`, sonuçlar `validation.json` içindedir. `release-gate.json` commit alanı koşunun HEAD'idir; `workingTreeDirty=true` ile son kaynak dosyaları ayrıca receipt'te eşlenir. Snapshot, master ve bu dal birbirinin yerine kanıt sayılmadı.

## Yapılanlar

- Sahibin seçtiği **Kudret / Might**, kart/operasyon/önizleme/eğitim/Mühür açıklaması ve dünya rozeti boyunca kullanılır. Kart hasar çarpanını, yardım sayının birim türünden başladığını ve işlemlerle değiştiğini açıklar. Kendi seçili askerlerinin toplamı gösterilir; işçilerin Kudreti olmadığı açıklanır. Bilinmeyen düşman sayısı `?` kalır. Teknik `Value` alanları/şema, oyuncu/model ham içeriği ve sayısal denge değişmedi.
- Ortak katalogda eski yazılmış cümleler için alias korundu; bilgi tabanı açıklamaları/ad alias'ları güncellendi. RAG düz metin üzerinden çalışır, ayrı embedding/index yok. Ücretsiz yerel AI paketi yeniden üretildi; iki ücretli modelin gerçek yanıt kalitesi denenmedi.
- Dar HUD iki satıra geçer; çağ, hava, ağ, AI durumu ve açılır panel üst üste binmez. Uzun AI durum metni mevcut kaydırmalı açıklama bileşenini kullanır. Geniş düzene geri dönüş kontrol edildi.
- **F2 son saldırı**, **Shift+F2 askeri bina**. Modifiye tuşlar, yazma/ayar modalı ve Esc korumaları ayrımı korur. Açık tuş ayarı sırasında önceden başlamış minimap sürüklemesi de dünyayı oynatmaz. Minimap simgeleri üzerine gelince açıklanır; düşman kartındaki takım adı P1/P2 biçimindedir.
- %125 UI ölçeğinde 1366×768 menüde son iki seçenek sürüm yazısıyla çakışıyor, Çıkış dışarıda kalıyordu. Kısa tuvalde dekoratif amblemin alanı geri kazanılır; altı düğme, 64 birim hedef yüksekliği ve 26 punto etiket korunur. Normal yüksekliğe dönünce özgün yerleşim geri gelir. Giriş animasyonu düğmelerin kendi konumunu korurken grup taşınır.

## Güncel kanıt

- Unity 6000.6.0f1, derleme temiz; **17/17** mevcut ReleaseGate grubu geçti. Tarihsel RC01 raporu yerine geri kondu; bu koşu yalnız buradaki `release-gate.json` dosyasıdır.
- `UiClarityChecks`: 1280×720, 1366×768, 1440×1080, 1920×1080, 2560×1440, 3440×1440, 3840×2160 × %80/%100/%125 × TR/EN = **42** geometri. Üst şerit ve altı menü eylemi/sürüm/başlık sınırları, 1900→1920 şerit ve 1007→1080 menü geri dönüşü geçti (`layout.csv`). Bu, bütün olası dinamik metinlerin veya fiziksel ekranların kabulü değildir.
- Güncel InputComfort/CommandHud geçti. Yeniden atama/bozuk tercih geri dönüşü, azaltılmış hareket/parlama ve açık zafer animasyonunda tercih değişimi kapsanır. Sessiz, sıfır bütçeli kontrollü Play'de gerçek Input System sanal klavyesi F2/Shift+F2/modal/minimap kontrollerini geçti; fiziksel klavye değildir.
- Gerçek MainScene'de bot olmadan yerel Small/seed42 maç başlatıldı. `FogVisionChecks` kaynak/garnizon/son görülen bina/host görüş kodlaması kontrolleri geçti: 112×112 görüş, 4299 B ham/299 B gzip; P1 üç birim fixture'ında p50 0,026 / p95 0,030 ms. Bu küçük fixture performans veya Photon kabulü değildir.
- **7/7 ücretsiz Python** bilgi erişimi/paket testi (`python-free.xml`). Kudret/Might soruları doğru bilgi kaydını buldu; paket 224 dosya, kaynak receipt ve bootstrap doğrulandı. Ücretli/model çağrısı0.
- `initial-*` kareleri önceki kontrollü boş Play fixture'ıdır; gerçek harita değildir. `clip-probe-en.png` bir maske incelemesidir, doğrulanmış kırpma hatası değildir. `before-menu-tr.png` menü hatasının önceki görüntüsüdür. `final-menu-tr.png` son düzeltilmiş 1366×768/%125 menü; `final-menu-en-4k.png` ve `final-settings-en-4k.png` 3840×2160/%125 GameView görüntüsüdür. Fiziksel 4K cihaz değildir. `final-world-tr.png` gerçek yerel haritadır; `final-might-tr.png` aynı maçta kontrollü eklenen kendi mızrakçısının Kudret/yardım kartıdır. `final-settings-tr.png` menü düzeltmesinden önceki ayarlar kontrolüdür, arka planı tarihsel kalır.

## Testin profil yan etkisi

Eski InputComfort kontrolü zafer coroutine'ini ilerletirken gerçek `MatchReport.Build` yolunu çağırıyordu. Bu görevdeki altı başarılı çalıştırmanın ikişer sentetik zaferi (12 maç/12 galibiyet) kişisel sayacı artırmıştı. Zafer panelinin mevcut animasyonu ayrı özel metoda alındı; test artık yalnız onu çalıştırır, normal coroutine'in yalnız ilk beklemesini görüp bırakır. Oyundaki gerçek sonuç kaydı ve animasyon sırası korunur.

Yalnız bu göreve ait 12 artış geri alındı; diğer profil alanları aynı kaldı. Önceki birincil/yedek özel `scratch` altında korundu; yedek, düzeltilen geçerli profil ile yenilendi. Bu byte-for-byte eski yedeğe dönüş iddiası değildir. `profile-recovery.json` işlemin sayısal kaydıdır; kişisel profil dosyaları Git'e alınmadı. Son InputComfort/CommandHud ve son iki Play oturumunda profil hash'leri değişmedi; test sonrası yedek de aynı kaldı.

## Kabul eşlemesi ve açıklar

| Envanter | Bu teslimde kanıtlanan | Kalan kabul |
|---|---|---|
| 78 | Güncel ribbon çakışması ve geri dönüş düzeltildi; gerçek yerel maç başlığı | Diğer preset/map bilgisinin host/client eşliği, tüm uzun durumlar |
| 79 | Katalog/Might/alias/gizli sayı/ortak veri kontrolü; TR/EN kareler | Tüm provider/geometri/önkoşul/zafer/dinamik durumların görsel matrisi; gerçek model terminolojisi |
| 80 | F2 ayrımı, modal minimap/klavye, mevcut rebinding kontrolleri | Fiziksel TR/EN klavye; modal legacy Space/Enter/Ctrl+A ve tüm kamera tuşlarının uçtan uca matrisi |
| 81 | Simüle tuval ölçeği/geometrisi | Windows Player imleç/high-DPI, cursor zoom, alt-tab ve fiziksel fare |
| 82 | Formasyon/hareket kodu değiştirilmedi | Dört diziliş/right-drag/köprü/dar geçit/trafik/kesilen emirlerin güncel canlı kabulü |
| 83 | Güncel solo görüş/garnizon/last_seen/kodlama kontrolü | Photon eşi, su/harita sınırı ve uzun gerçek maç görüntüleri; V01 sahip kabulü korunur |
| 84 | Kudret/P1-P2, bilinmeyen sayı, minimap legend; gerçek küçük maç | İki takım/üç zoom/gri ton/kalabalık/fırtına/kalite insan matrisi |
| 85 | Dünya/LOD/dekor verisi değiştirilmedi | M/L dört kenar, hareketli kamera, gölge/dekor ve uzun maç |
| 86 | Sanat/animasyon assetleri korunur | Tarla/kule/sur/bayrak, kırmızı takım ve zoom sahip kabulü |
| 91 | Menü 42 geometri, TR1366 ve EN simüle4K; mevcut hareket/parlama kontrolü | Bütün azaltılmış atmosfer/aktif efekt geçişlerinin canlı matrisi, fiziksel4K/insan kabulü |

Azaltılmış atmosfer mevcut FogComposite pus çarpanına bağlıdır; bütün hava efektlerini kapattığı iddia edilmez. Mapped master audit sınırları: §1.2'nin visibility/Value/HUD ve gerçek iki-process kanıt ayrımı, §2'nin fog/visibility ve authoritative UI bilgisi. Yerel Language/PlayerInformation/PlanApproval/AtomicPlan/NetworkReplica kapıları bu sınırları yeniden kontrol etti; gerçek ağ ve insan kabulünü kapatmaz. Tam faz/master audit kapanışı yapılmadı; 07/09–11 ve 14/15 ortak kabulleri açık.

Kullanıcı kalite ayarı,272 AN görseli ve önceki173 animasyon/controller/prefab/alet dosyası korundu. Yeni asset/bağımlılık/lisans yok; bütün Play koşuları sessiz. Test geçici dil/UI ölçeği/bütçe/GameView değişiklikleri geri alındı; MainScene temiz ve Editor sessiz bırakıldı. Son oturum Console'da kaynağı belirlenmemiş Curl52 hatası ve8766 portu dolu/harici dinleyiciye dokunulmadı uyarısı var; C# derlemesi temizdir, sıfır Console hatası veya çalışan AI bağlantısı iddia edilmez. Harici servis kapatılmadı.
