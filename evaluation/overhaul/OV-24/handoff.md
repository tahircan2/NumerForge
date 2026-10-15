# OV-24 — siluet darboğazı, sınırlı deneme sonucu

2026-10-16. Windows release, Unity 6000.6.0f1, i5-11400H / RTX 3050 Ti Laptop, D3D12, 1920×1080 High/SMAA, Small seed 1001, sabit kamera, 200 Player1 birim (beş sınıf döngüsü), her 5 s hareket, 10 s ısınma + 60 s örnek. Tüm koşular odaklı (`unfocusedSamples=0`), ekran görüntüsü alındı. Kare P95 hedefi ≤20 ms.

| Koşu | Kare P50/P95/P99 ms | CPU ana P95 | GPU P95 | Karar |
|---|---:|---:|---:|---|
| Siluet kapalı, yalnız tanı | 17,69 / 19,55 / 20,65 | 13,92 | 16,06 | Görsel örtü kaybı: ürün çözümü değil. |
| Malzeme yuvası sayısı önbelleği | 20,41 / 22,91 / 24,48 | 20,94 | 16,63 | Kazanç kanıtlanmadı; geri alındı. |
| İki kareye bölünmüş komut tamponu | 19,63 / 22,23 / 31,74 | 21,86 | 16,31 | Nihai tabanla eşit P95, daha kötü P99; geri alındı. |
| Orijinal kod ve prefab geri yüklenip yeniden derlendi | 20,07 / 22,25 / 29,94 | 21,27 | 16,14 | Teslim edilen taban; hedef açık. |

`UnitSilhouette` her kare ana ve küçük parça render'larını stencil maskesine, ana render'ları tekrar örtü geçişine çiziyor. Prefab envanterinde Spearman 4+1, Archer 4+1, Cavalry 13+6, NumericAdept 5+1, Siege 21+8 malzeme yuvası / ana yuva bulundu. Eşit sınıf dağılımında yaklaşık 2.560 ek `DrawRenderer` komutu/kare. Maliyet CPU ana iş parçacığında yoğun; siluet kapalı ve açık sonuçlarını farklı ölçüm gürültüsüyle doğrudan çıkarma olarak değil, darboğaz göstergesi olarak yorumla. Unity'nin `DrawRenderer` API'sinde bir çağrıyla bütün alt ağları çizme sözü yok: alt ağ seçilir. [Unity 6 API](https://docs.unity3d.com/cn/current/ScriptReference/Rendering.CommandBuffer.DrawRenderer.html).

**Deney sınırı:** Adayları derlemeden önce `ArtReadabilityChecks` geçti, derleme ve konsol hata vermedi. Bu test görsel eşdeğerlik veya gerçek maç kabulü değildir. Editor, `PF_UNIT_Cavalry.prefab` içindeki iki AABB'yi tesadüfen yeniden serileştirdi; iki aday derlemesi bunu içermiş olabilir. Prefab ve tüm deneme kodu geri alındı; son derleme/koşu temiz kaynakla yapıldı. Bu yüzden adayları kesin nedensel regresyon diye değil, ölçülmüş kazanımı olmayan denemeler diye değerlendiriyoruz.

**Sonraki ölçülü tasarım:** Aynı özgün render/animasyon verisini koruyan tek alt ağlı örtü vekili önce yalnız bir at ve bir kuşatma prefabi üzerinde çevrimdışı üretimle kanıtlanmalı. Kaynak ve vekil iskelet pozu bütün kliplerin farklı evrelerinde karşılaştırılmalı; görünür çizim olmadan `DrawRenderer` ile çalışması ve GPU skinning/bellek maliyeti mikro denemede ölçülmeli. Ardından 42/200 aynı koşu ve üç zoomda ağaç, taş, bina; iki takım, seçim, fog, kamera değişimi kontrol edilmeli. Vekil eklemek maliyeti düşürmüyorsa bu yol bırakılmalı. Eski OV-16 WIP (`d3649354`) de regressif ve aktarılmadı.

Audit Faz 6.1 seçim/örtü sunumu: değişiklik yok, kabul durumu değişmedi. Gerçek 10 dakikalık savaş/ekonomi, iki istemci, Medium/Large, bellek/GC ve sahip görsel kabulü `PENDING_VERIFICATION.md` içinde açık. Tam master audit faz kapanışı için saklıdır.
