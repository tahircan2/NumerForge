# NF-18 — Kural botu çağ rezervi kontrol/aday örneklemi

Kaynak master 3eb43871. Aynı Small_1v1 seed 13061, Normal/Normal, hipotez 0, 8x, 25 dakika sınırı. Kontrol 20261106T140832468; aday 20261106T141408930. Aynı veri parmak izi. Kaynak ağacı görev belgeleri ve önceden var olan QualitySettings farkını içeriyordu. Adayın ölçülen kaynak değişikliğinin sıfır bağlamlı diff kaydı candidate.patch içinde, SHA-256: BA0A5D6DC6300A07F8E31CC43A3A6220FF927C80E737C2BAE6257083F8F15E5C.

| Koşu | Oyun dakikası | Gerçek bitiş | Kazanan | Son çağ P1/P2 | Başarılı operasyon P1/P2 |
|---|---:|---|---|---|---|
| Kontrol 1 | 9,32 | Zafer | P1 | I / I | 5 / 0 |
| Kontrol 2 | 11,99 | Kanıt | P1 | I / I | 8 / 5 |
| Aday 1 | 13,33 | Kanıt | P2 | I / I | 9 / 13 |
| Aday 2 | 9,72 | Zafer | P2 | I / II | 8 / 13 |

Süre sınırına takılan maç yok; LLM direktif/fallback dört maçta sıfır. İkinci aday maçının geçici salt okunur örneklemesi 487,9 oyun saniyesinde başladı. P2 araştırması 517,9 saniyede kuyruktaydı, 547,9 saniyede Çağ II ve sonraki çağ hedefi görüldü. İlk aday maçında araştırma kuyruğu örneklenmedi; final çağından önce hiç araştırma başlamadığı çıkarılamaz.

Bu örnek bir sonraki çağa bütçe ayırma ve ortak araştırma yolunun canlı çalışabildiğini destekler. Genel kazanma oranı, taraf adaleti, operasyon gücü, zorluk eğrisi veya insan maç süresi hakkında sonuç vermez. Aynı seed tekrarları deterministik değil; kazananın P1'den P2'ye dönmesi tek başına iyileşme değildir. Kontrol/aday P1 asker maliyeti karşılayamama oranları yaklaşık %67/%62 ve %68/%77, P2 yaklaşık %64/%72 ve %55/%69; ekonomik sinyal karışık, genel refah artışı iddia edilmez. Bu metrik üretici/teknoloji/nüfus önkoşullarını kontrol etmez.

Teslim edilen davranış: kural botu yalnız çağ ilerleten stratejisinde sıradaki mevcut çağı yatırım hedefi yapar. Önceki yatırım koruması kullanılır. İşçi, ev, önkoşul, eksik ordu dalgası ve tehdit istisnaları, araştırma ödenip kuyruğa alındıktan sonra rezervin kalkması iki takımda doğrulandı. Başarılı LLM yolunun seçtiği hedefe dokunulmaz; model hatasında kural politikası çalışır. Oyun verisi ve sayısal denge katsayısı değişmedi.

15/15 teslim kontrolü geçti. Kullanıcı profili yalıtıldı, oyunlar sessizdi, Play kapatıldı ve sahne/ürün/ses/seed/hipotez ayarları geri alındı. İnsan solo/PvP, Easy/Hard geniş örneklemi, 15–25 dakika hedefi, gerçek model ve modelden kurala geçişin canlı kabulü açık. Koşu, bir davranış iyileştirmesinin sınırlı kanıtıdır; dengelenmiş oyun kabulü değildir.
