# CP15-10A — Plan önizlemesi ve bildirim merkezi

2026-11-12. Sahibin isteği: yalnız10A ve çanlı bildirim merkezi;10B/10C bu sürümden çıkarıldı,11 sonraki ayrı iştir. İlk taban `d8951cbb`; dal `codex/10a-plan-notifications`.

## Davranış

Plan satırına tıklama BUILD ayak izini, MOVE kendi birlikleri/hedef ilişkisini, CAST izinli hedef/alanını, hedefli TRAIN varış noktasını gösterir. RESEARCH ve konumsuz üretim yer uydurmaz. Marker collider/worker/site oluşturmaz; mevcut insan onayı/validator/executor değişmez. Açıklama planı/önizlemeyi korur; gizlemede çizim gizlenir, tekrar açmada aynı plan kalır; ret/onay/yenileme/maç sonu/kopmada eski çizim kalmaz. Yön çizgisi hesaplanmış güvenli yol veya ETA değildir.

Kudret açıklaması OperationService matematiğini kullanır. Bilinen anlık etki/clamp/süre gösterilir; gizli değer okunmaz. Önceki geçici/alan/hareket/yaklaşma etkisi kesin gelecek sonuç gibi sunulmaz. Mevcut maliyet/Esans tahmini korunur. Önizleme malzemesi yalnız ilk kullanımda oluşturulur; açılmamış panel dünya çizim kaynağı ayırmaz.

HUD'daki çan native UI geometrisidir; yeni resim/font/paket yok. Okunmamış rozeti ve üç bölüm: Mühür görevleri, Mühür sonuçları, genel bildirimler. Eski Kanıt adı ayrı bir mekanik yaratmaz. Canlı Mühür hedefi/süresi/kendi toplamı/skor, geçmişten ayrı kalır. Tek kaydı silme, okunanları/tüm geçmişi temizleme;8sn içindeki aynı mesaj/konum birleştirme; okunmuş genel kaydı5dk sonra silme,120 kayıt sınırı. Mühür geçmişi otomatik süreyle silinmez, kapasite/kullanıcı temizliği sınırları geçerlidir. Bölüm açılması o bölümün mevcut kayıtlarını okundu sayar; yeni kayıt paneli zorla açmaz. Konuma git kaydedilmiş izinli konuma kamera taşır, canlı gizli düşman izlemez ve emir vermez. Geçmiş bu maça aittir; eski mesajlar geldikleri dilde kalır, arayüz TR/EN değişir.

## Araştırma / kapsam

[Görevdeki kaynak/karar kaydı](../../../docs/archive/tasks/CP15-10A-plan-notifications.md). Factorio'nun uyarıdan konuma gitme ilkesi ve Carbon'ın geçici/kalıcı bildirimi ayırması kullanıldı; NumerForge gruplama/saklama politikası bizim çıkarımımız. Otomatik çözüm/işlem optimizasyonu, otomatik onay, yeni ekonomi/mod/replay/servis yok.10B/10C'nin eski seçimi tarihsel tutulup sahibin güncel kapsam kararı belgelendi.

## Doğrulama durumu

İlk kaynakta17/17 ReleaseGate, derleme, yeni geçmiş/projeksiyon kontrolleri ve42 TR/EN çözünürlük/ölçek yerleşimi geçti. Sessiz, bütçe0, ayrı `NumerForge HUD Verification` profilinde sekiz satır/beş eylem, gizli/konumsuz hedefler, kapanma/yeniden açma/yerine geçme, dünya değişmemesi, kategori/okunma/silme/konum/gerçek çan mesh'i ve düğme metni geçti. Normal yumuşak kamera hareketi ayrı karelerde6m değişimle, Esc yalnız çekmeceyi kapatarak ve açıklama mevcut planı koruyarak doğrulandı. Ham sonuçlar aynı klasörde.

İlk AI paketi yeni tabanla eşleşmedi; mevcut build_package.py ile yeniden üretildi, ücretli API çalıştırılmadı. `release-gate-failed.json` bir ara derleme hatasında alınmış başarısız kayıttır; sonraki PASS yerine sayılmaz. İlk çan CanvasRenderer bağımlılığı ve küçük Locate metni düzeltildi; Editor yenilemesinin geçersizleştirdiği oturumlar kullanılmadı. İlk aynı-kare kamera hareketi beklentisi smooth API için yanlıştı; kareler arası kontrol ayrı yapıldı. Console'daki Curl52 ve Editor GC-handle geçmişi bu görevde çözülmüş sayılmadı.

Görüntüler kontrollü Editor fixture'ıdır: Mühür durumu, çağ, Esans ve gösterim birlikleri elle hazırlanmıştır; doğal denge/model/Photon/Player kanıtı değildir. Kişisel profil yerine ayrı ürün profili kullanıldı; gerçek profil hash'i başlangıçla aynı. Geçici ürün adı, UI dili/ölçeği, bütçe ve GameView geri alındı; MainScene temiz, ses kapalı. GameSettings.Apply'ın değiştirdiği iki geçici kalite/vsync alanı ve orijinal kullanıcı dosyası byte olarak geri alındı. Önceki VIS görevindeki profil farkının sebebi çözülmüş varsayılmaz.

**Son entegrasyon:** `origin/master`2d569f2f (QUICK-ACCESS-1 ve AI-STALE-PLAN-REFRESH), f8d1d816 ile korundu. Toast(message, position) API'si eski tıklanabilir/Space davranışını korur; aynı konumlu mesaj genel geçmişe de girer. Gruplu API aynı girişe bağlandı. Boştaki işçi/üretim, N/inşa, işçi grubu ve AI yenileme kodu bu PR'da yeniden yazılmadı. Birleşmiş kaynakta17/17 gate, QuickAccess/Language/yeni kontroller ve42 yerleşim yenilendi; taze sessiz profilde RunLive tekrar geçti. Resimler birleşmiş kaynaktan yenilendi. Üretim kodunda sonrasında yalnız XML açıklamasının yeri düzeltildi; temiz derleme/gate son hali kapsar. `source-receipt.json` test edilen byte'ları ve paket kimliğini bağlar.

Son temizlikte gerçek profil hash'i yine aynı, MainScene temiz, Play kapalı/ses kapalı, geçici görünüm/bütçe/ürün adı ve ayarlar geri alındı. Kalite dosyası başlangıç hash'iyle ve272 görselin tamamı hash'leriyle doğrulandı. Bu görevin profil koruma kontrolü PASS'tir; eski VIS farkı tarihsel açık olarak kalır.

## Açık kabul

Gerçek Photon iki eş/bağlantı kesilmesi/rövanş ve yeni Windows Player/fiziksel klavye-fare/high-DPI kabulü yapılmadı. Ücretli gerçek model cevabı/strateji kalitesi denenmedi; yeni sağlayıcı çağrısı0. Minimum donanımda120 kayıt/kalabalık/harita-hava-zoom performansı ve sahip nihai kullanılabilirlik/görünüm kabulü açık. Mapped10A ve HUD/görüş/onay sınırları yerel kontrol edilir; tam master audit/faz veya11 kapanışı değildir.
