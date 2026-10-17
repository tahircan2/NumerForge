# OV-29 — AA kanıtı düzeltmesi

2026-10-17 · `codex/ov29-aa-evidence`.

`VisualBenchmark` JSON'larındaki gerçek `postAa` ve `frameCap` alanları okundu. OPT-01, OPT-02, OPT-03'ün raporlanan taban ve aday 200 birim koşularında mod `TemporalAntialiasing` ve sınır 200 FPS; OPT-04 42 birim duman koşusunda da aynı. Handoff başlıkları ve OPT-01 görevindeki "High/SMAA" koşul metni gerçek ölçümü yanlış tanımlıyordu. OPT-01…03'ün kendi taban/aday çiftleri aynı modda olduğundan iç kazanım karşılaştırması geçerlidir.

OV-26'nın iki 60 s tabanı High/SMAA/200 FPS idi. OV-27 A High/SMAA/144 FPS, B High/FXAA/144 FPS çıktı. Dolayısıyla OV-27'nin "iki aynı ayarlı temiz tekrar" ve OV-26'ya göre tekrarlanan 1,8–2,3 ms P95 kazancı iddiası kanıtlanmış değil; OV-27 → OPT-03 mutlak P95 farkı da tek değişkenli A/B değil. OV-27'nin poz/geometri/piksel doğrulaması ve aynı renderer maske mimarisi sağlam, fakat milisaniye etkisi için eş ayarlı kontrollü ölçüm gerekir.

Yalnız rapor/görev/kuyruk metni düzeltildi. Oyun kodu, benchmark davranışı ve JSON kanıtı değiştirilmedi. Güncel master'da sakin sistem High/SMAA 200 birim ve gerçek maç/iki istemci doğrulaması açık kaldı. OV-28'in High/SMAA odaklı güncel koşusu Firefox ~1,36 CPU çekirdeği kullanırken yapıldığı için bu boşluğu kapatmaz.
