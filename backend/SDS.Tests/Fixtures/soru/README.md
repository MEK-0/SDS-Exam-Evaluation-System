# Soru kâğıdı fixture'ları (T5a-06)

Tamamen kurgusaldır; gerçek kişi, ders sorumlusu ya da sınav yoktur. Her iki dosyada da kasıtlı bozuk sorular vardır.

Üretim (tek seferlik; çıktılar commit'lenir):

```bash
python3 -m venv venv && venv/bin/pip install reportlab==5.1.3 python-docx==1.2.0
venv/bin/python uret.py /yol/DejaVuSans.ttf .
```

- `soru-kagidi.pdf`: reportlab ile, **gömülü TrueType alt kümesi** (DejaVu Sans) kullanılarak üretildi; Türkçe karakter çıkarımı bu dosyayla sınanır. DejaVu fontları serbest lisanslıdır (Bitstream Vera + Arev lisansı; gömme ve yeniden dağıtım serbest, https://dejavu-fonts.github.io/License.html). 3 sayfa: sorular 1-4, 6, 7 (5 atlanmış, 4'te C şıkkı yok, 6'da çelişen cevap) / yalnız görsel / cevap anahtarı (7 okunamaz).
- `soru-kagidi.docx`: python-docx ile. 2'de denklem şık, 3'te görsel, 4'te Word otomatik numaralandırmalı şıklar, 5 açık uçlu; cevap anahtarı tablo içinde ve 2, 3 için yazılan harfler okunabilen anahtar girdileridir.
- `soru-parolali.pdf`: parola korumalı PDF (parola `kurgu-parola`); "ayrıştırılamadı" yolunu sınar.
