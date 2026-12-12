---
baslik: Öğretim Elemanı Kullanıcı Kılavuzu
rol: Öğretim Elemanı
---

## 1. Bu rol neler yapabilir, neler yapamaz?

Öğretim elemanı, sorumlusu olduğu derslerde sınavları oluşturur, puanlar, analiz eder ve dönem sonunda raporu Bölüm Başkanlığı'na gönderir.

| Yapabilir | Yapamaz |
| --- | --- |
| Sorumlusu olduğu dersleri görmek ve yönetmek | Sorumlusu olmadığı bir dersi görmek |
| Değerlendirme planını (Vize %40 / Final %60 gibi) belirlemek | Ders açmak, derse sorumlu atamak (Bölüm Başkanlığı yapar) |
| Dersine yardımcı öğretim elemanı eklemek ve çıkarmak | Not politikasını (harf sınırları, fakülte ağırlıkları) değiştirmek |
| Çoktan seçmeli, açık uçlu ve karma sınav oluşturmak; 5 adımlı sihirbazla puanlamak | Dönem kapandıktan ya da rapor gönderildikten sonra içeriği doğrudan düzenlemek |
| Not düzeltmek, bonus vermek (gerekçeli) | Raporu kabul etmek ya da revizyon istemek |
| Sınav analizi ve dönem değerlendirmesi üretmek; yapay zekâ taslağını onaylamak | Yapay zekâ metnini onaylamadan rapora koymak (hiçbir yapay zekâ çıktısı kendiliğinden kaydedilmez) |
| Raporu **Bölüm Başkanlığına Gönder**mek, geri çekmek | |
| **İşlem Kayıtlarım**'dan kendi ve yardımcılarının işlemlerini izlemek | |

## 2. Sisteme giriş ve şifre değiştirme

1. **https://sds-selcuk.duckdns.org** adresini açın.
2. **E-posta** ve **Şifre** alanlarını doldurup **Giriş Yap**'a basın. İlk girişte Bölüm Başkanlığı'nın ilettiği geçici şifreyi kullanırsınız.

![Giriş ekranı](gorseller/ortak-01-giris.png)

3. İlk girişte şifre değiştirme sayfası açılır; yeni şifrenizi belirleyip **Şifreyi güncelle**'ye basın.

![Şifre değiştirme](gorseller/ortak-03-sifre-degistir.png)

## 3. Ders panosu ve ders sayfası

Giriş sonrası **Derslerim** sayfası, sorumlusu olduğunuz dersleri kart olarak listeler. **Akademik Yıl** ve **Dönem** listeleriyle süzebilirsiniz. Bir derse tıklayarak ders sayfasını açın. Üst menüde **Derslerim**, **Soru Bankası** ve **İşlem Kayıtlarım** bulunur.

![Derslerim](gorseller/hoca-01-pano.png)

Ders sayfasında şunlar yer alır:

- **Bölüm başkanlığı raporu** durumu (Taslak, Gönderildi, Revizyon İstendi, Kabul Edildi) ve ilgili düğme (**Bölüm Başkanlığına Gönder** ya da **Geri Çek**).
- **Vize**, **Final**, **Bütünleme** kartları; her birinde **Sınav işlemleri** menüsü (**Yeni Sınav Girişi**, **Sınavı Düzenle**, **Analiz**).
- **Dönem Değerlendirme** kartı; Vize ile Final ya da Bütünleme tamamlanınca açılır.
- **Diğer Bileşenler:** Proje, Ödev, Uygulama, Kısa Sınav.
- **Ders Raporları:** Öğrenci Raporu, Öğrenme Çıktısı Raporu, Ders Değerlendirme Dosyası.
- **Değerlendirme Planı** ve **Yardımcılar** bölümleri.

![Ders sayfası](gorseller/hoca-02-ders-sayfasi.png)

> Rapor Bölüm Başkanlığı'na gönderilmişse sayfanın üstünde "Rapor bölüm başkanlığına gönderildi. Değişiklik için raporu geri çekin veya revizyon bekleyin." şeridi görünür ve ders salt okunurdur. Düzenleme için raporu geri çekin (bkz. Bölüm 13).

## 4. Değerlendirme planı

Dersin dönem notu; Vize grubu ve Final grubunun yüzdelerinden oluşur. Kayıtlı plan yoksa fakülte not kuralındaki ağırlıklar (ör. Vize %40, Final %60) kullanılır.

1. Ders sayfasında **Değerlendirme Planı** bölümüne inin.
2. **Vize grubu yüzdesi** ve **Final grubu yüzdesi** alanlarını girin (toplamları 100 olmalıdır).
3. Her grubun içinde sınavların ve alt bileşenlerin (**Proje**, **Ödev**, **Uygulama**, **Kısa Sınav**) payını belirleyin; **+ Bileşen ekle** ile bileşen ekleyin. Her grubun altındaki **grup içi toplam** 100 olmalıdır.
4. **Bütünleme kuralı** listesinden kuralı seçin: **Fakülte kuralı**, **Doğrudan yerine geçer** ya da **Yalnız lehineyse**.
5. Aynı bileşende birden çok sınav varsa **Aynı bileşendeki sınavlar** listesinden **Eşit ağırlıklı ortalama** ya da **En son tamamlanan sınav**'ı seçin.
6. **Gerekçe**yi yazıp **Planı Kaydet**'e basın. Gerekçeye öğrenci adı ya da numarası yazmayın.

![Değerlendirme planı](gorseller/hoca-04-degerlendirme-plani.png)

Her kayıt **Sürüm geçmişi**'ne yeni bir sürüm olarak eklenir. Planı yalnızca dersin sorumlusu değiştirebilir; dönem kapandığında ya da rapor gönderildiğinde plan da salt okunur olur. Devamsız kalınan sınav dönem notunda 0 sayılır; ağırlığı olan bir bileşenin sınavı tamamlanmamışsa öğrenci için "Eksik veri" görünür.

## 5. Yardımcı atama

1. Ders sayfasında **Yardımcılar** bölümüne inin.
2. **Yardımcı ara (ad, soyad veya kullanıcı adı)** kutusuna yazarak sistemdeki öğretim elemanlarını arayın ve listeden seçin.
3. Yardımcı listeye **Yardımcı** rozetiyle eklenir; dersin sorumlusu **Sorumlu** rozetiyle görünür.
4. Yardımcıyı çıkarmak için satırdaki **Yardımcıyı Kaldır** düğmesine basın.

![Yardımcı atama](gorseller/hoca-05-yardimci-atama.png)

Yardımcı, sınav işlemlerinde sizinle aynı işlemleri yapabilir ancak yardımcı ekleyemez ve raporu gönderemez; yaptığı her işlem kendi adıyla kaydedilir (bkz. Yardımcı Öğretim Elemanı Kılavuzu).

## 6. Sınav oluşturma

1. Ders sayfasında sınavın türünün (**Vize**, **Final**, **Bütünleme**) kartında **Sınav işlemleri**'ni açın ve **Yeni Sınav Girişi**'ni seçin.

![Sınav işlemleri menüsü](gorseller/hoca-07-sinav-islemleri-menu.png)

2. Sınav biçimini seçin:
   - **Çoktan Seçmeli:** Optik okuyucu dosyasından puanlanır (5 adımlı sihirbaz, Bölüm 7).
   - **Açık Uçlu:** Soru bazlı puan girilir (Bölüm 8).
   - **Karma:** Hem optik hem açık uçlu bölümü olan sınavlar için; optik adımlarına ek olarak sihirbazda bir **Açık Uçlu Puanlar** adımı bulunur.

![Sınav türü seçimi](gorseller/hoca-08-sinav-turu.png)

## 7. Çoktan seçmeli sınav sihirbazı (5 adım)

Sihirbazın üstündeki adım göstergesi hangi adımda olduğunuzu gösterir: **Dosya Yükleme → Cevap Anahtarı → Veri Eşleştirme → Not Düzenleme → Öğrenme Çıktıları**. Önceki adımı **Geri** düğmesiyle açabilirsiniz.

### Adım 1 — Dosya yükleme

1. **Optik Form Şablonu** listesinden sınavda kullanılan şablonu seçin (şablonları Dekanlık tanımlar).
2. **Optik Okuyucu Dosyası (.txt)** kutusunda **Dosya Seç** ile optik okuyucunun çıktısını seçin.
3. **Sınıf Listesi (.xlsx)** kutusunda **+ Dosya Ekle** ile OBİS sınıf listesini seçin; en fazla 2 liste eklenebilir. Beklenen biçim için **Sınıf Listesi Formatı Nasıl Olmalı?** bölümüne bakın.
4. **Dosyaları Yükle**'ye basın; dosyalar doğrulanır. Sorun varsa satır numarasıyla açık bir hata gösterilir. Başarılıysa **İleri**'ye geçin; dosyaları değiştirmek için **Dosyaları Değiştir**'i kullanın.

![Dosya yükleme](gorseller/hoca-09-sihirbaz-1-dosyalar.png)

**Boş optik form indirme:** Sayfanın sağ üstündeki **Boş Optik Form İndir** düğmesi, seçili şablona göre doldurulmaya hazır boş bir optik form üretir.

**Kitapçık başına sınav kâğıdı (isteğe bağlı):** Sayfanın altındaki **Sınav Kağıdı** bölümünden her kitapçık için (**A Kitapçığı Kâğıdı Yükle**, **B Kitapçığı Kâğıdı Yükle**) PDF ya da Word (.docx) sınav kâğıdı yükleyebilirsiniz (en çok 10 MB). Sistem soruları ve şıkları ayrıştırır; Word dosyaları doğrudan, PDF dosyaları **Yapay Zekâ ile İncele** düğmesiyle yapay zekâ yardımıyla ayrıştırılır. Sonuç yalnız bir öneridir: **Sonuçları İncele** ile soruları kontrol edip düzeltmeniz ve onaylamanız gerekir; onaylamadan hiçbir şey cevap anahtarına geçmez.

![Sınav kâğıdı alanı](gorseller/hoca-10-sinav-kagidi-alani.png)

### Adım 2 — Cevap anahtarı

1. **Maksimum Puan** ve **Soru Sayısı**'nı girin, **Soruları Oluştur / Güncelle**'ye basın. **Puanları Dinamik Dağıt** işaretliyse puan sorulara eşit bölünür (ör. 25 soru, 100 puan: soru başına 4). Bir sorunun birden çok şıkkını doğru saymak için **Birden fazla şıkkı doğru kabul et**'i işaretleyin.
2. Her kitapçık (A, B) için cevap anahtarını üç yoldan girin:
   - **Optikten seç:** Optik dosyadaki cevap anahtarı satırını (ör. "Cevap Anahtarı A") ya da bir öğrenci satırını seçin.
   - **Sınav kağıdından doldur:** Bölüm 7'deki onaylı sınav kâğıdından cevapları aktarır. Kâğıt onaylanmamışsa düğme kapalıdır ve "A kitapçığının sınav kâğıdı onaylanmamış" uyarısı görünür.
   - Soru kartlarındaki **A–E** düğmeleriyle elle işaretleyin. Geçersiz saymak istediğiniz soruda **İptal et**'i kullanın.
3. **Kaydet**'e, sonra **İleri**'ye basın.

![Cevap anahtarı](gorseller/hoca-11-sihirbaz-2-cevap-anahtari.png)

![Optikten seçilen cevap anahtarı](gorseller/hoca-12-cevap-anahtari-dolu.png)

### Adım 3 — Öğrenci eşleştirme

Sistem optik kayıtlarla sınıf listesini öğrenci numarasına göre kendiliğinden eşleştirir. Ekrandaki üç sayaç sizden ne beklendiğini gösterir: **Önerilen eşleşme**, **Girmedi önerisi**, **Geçersiz optik**. Önerileri tek tek inceleyip kabul edin; sınava girmeyen öğrenciler için **Sınava girmedi**'yi, geçersiz optik satırları için **Göz ardı et**'i kullanın, hatalı bir işlemi **Geri al** ile geri alın. Bekleyen eşleştirmeler **İleri**'ye bastığınızda kaydedilir ve öneriler siz kabul etmeden uygulanmaz. Optik verilerine göre herkes eşleşmişse "Eşleştirme adımı tamamlandı" görünür. Renklerin anlamı için **Renk Kodları**'na, işlemleri baştan almak için **Sıfırla**'ya bakın. **İleri** notları hesaplar.

![Veri eşleştirme](gorseller/hoca-13-sihirbaz-3-eslestirme.png)

### Adım 4 — Not düzenleme, bonus ve gerekçe

Tabloda her öğrencinin **Ham Puan**, **100'lük Karşılık**, **Eklemeler**, **Nihai Not** ve **Harf Notu** değerleri görünür. Üstteki kutudan öğrenciyi numara ya da isimle arayabilirsiniz.

![Not düzenleme](gorseller/hoca-14-sihirbaz-4-not-duzenleme.png)

- **Not düzeltme:** Öğrencinin **Nihai Not** kutusunu değiştirip **Kaydet**'e basın. Açılan pencerede **Gerekçe** yazılması zorunludur; gerekçeye öğrenci adı ya da numarası yazmayın. Düzeltmeler gerekçeyle denetim kaydına yazılır.
- **Bonus:** Öğrencilerin başındaki kutuları işaretleyin, **Bonus Ekle**'ye basın, bonus puanını ve gerekçeyi girin, **Bonusu Uygula**'ya basın. Bonus 100'ü aşmaz.
- **Proje notu içe aktarma:** **Proje Notları Yükle** ile OGRENCINO, ADSOYAD ve SINAVNOTU sütunlarını içeren bir Excel (.xlsx) dosyası yükleyin ve **Notları Yükle**'ye basın.

![Gerekçe penceresi](gorseller/hoca-17-not-gerekce.png)

![Bonus ekleme](gorseller/hoca-16-bonus-gerekce.png)

![Proje notu içe aktarma](gorseller/hoca-15-proje-notu-ice-aktar.png)

Notları **PDF İndir**, **Excel İndir** ya da **Word İndir** ile kaydedebilirsiniz.

### Adım 5 — Öğrenme çıktıları ve tamamlama

1. **Kitapçık Eşleme Önerileri:** İki kitapçığın sınav kâğıdı onaylandığında sistem A ve B kitapçığındaki soruların hangisinin hangisine karşılık geldiğini önerir. Yeniden üretmek için **Eşlemeyi Öner**'e basın. Öneriyi inceleyip **Kitapçık Soru Eşleştirme** tablosunda onaylayın ya da düzeltin ve **Kaydet**'e basın (tüm hücreler dolu olmalıdır). Önerilen eşleme siz kaydetmeden uygulanmaz.
2. **Öğrenme çıktıları:** Dersin öğrenme çıktıları Bologna verisinden gelir; eksikse **Öğrenme Çıktılarını Getir** ya da **Öğrenme Çıktısı Ekle** ile tamamlayın.
3. **Öğrenme Çıktıları – Soru İlişkilendirmesi** tablosunda her sorunun hangi çıktıyı ölçtüğünü işaretleyin. Bir soru birden çok çıktıyı ölçüyorsa puan paylarını girin; her sorunun toplamı 100 olmalıdır.
4. İsterseniz **Yapay Zekâ ile Öner**'e basın: yapay zekâ soru metinleri ve öğrenme çıktısı metinlerini (öğrenci bilgisi olmadan) değerlendirip işaretleme önerir. Öneri siz kabul edip **Kaydet**'e basmadan uygulanmaz.
5. **Kaydet ve Analizi Gör**'e basın. Sınav tamamlanır ve **Sınav Başarı Analiz Raporu** açılır.

![Kitapçık eşleme önerileri](gorseller/hoca-18-sihirbaz-5-ogrenme-ciktilari.png)

![Öğrenme çıktısı eşleştirme ve yapay zekâ önerisi](gorseller/hoca-19-ogrenme-cikti-eslestirme.png)

![Sınav tamamlandı: analiz](gorseller/hoca-20-sinav-tamamlandi.png)

> Tamamlanan sınavda sonradan yapılacak not düzeltmeleri "sınav kesinleşti" uyarısıyla gerekçe ister ve denetim kaydına yazılır.

## 8. Açık uçlu sınav ve soru bazlı puan girişi

1. **Yeni Sınav Girişi → Açık Uçlu**'yu seçin. Sihirbazın adımları: **Sınıf Listesi → Soru Sayısı → Not Yükleme → Not Düzenleme → Öğrenme Çıktıları**.
2. **Sınıf Listesi:** OBİS sınıf listesini (.xlsx) yükleyin, **Dosyaları Kaydet** ve **İleri**.
3. **Soru Sayısı:** **Soru Sayısı** ve **Maksimum Puan**'ı girin; **Eşit dağıt** soru azami puanlarını eşit böler, her sorunun azami puanını elle de değiştirebilirsiniz. Toplam, maksimum puana eşit olmalıdır. **Kaydet ve İleri**.
4. **Not Yükleme:** Puanları soru soru girin. **Excel Şablonu İndir** ile şablonu alıp doldurabilir, **Excel'den Yükle** ile toplu yükleyebilirsiniz. Sınava girmeyen öğrenci için **Girmedi işaretle**'yi kullanın. Boş hücre sıfır puan değildir; eksik giriş varken sınav tamamlanamaz. **Puanları Kaydet** ve **Not Düzenlemeye İlerle**.
5. Sonraki adımlar çoktan seçmelideki Not Düzenleme ve Öğrenme Çıktıları adımlarıyla aynıdır.

![Açık uçlu not girişi](gorseller/hoca-22-acik-uclu-not-girisi.png)

![Açık uçlu sınav sihirbazı](gorseller/hoca-21-acik-uclu-sinav.png)

## 9. Bütünleme, diğer bileşenler ve proje notu

- **Bütünleme:** Vize/Final gibi sınav oluşturulur (**Bütünleme** kartı → **Yeni Sınav Girişi**) ve aynı sihirbazdan geçer. Bütünlemenin ayrı ağırlığı yoktur; dönem notunda değerlendirme planındaki **Bütünleme kuralı** uygulanır: finalin yerine geçer ya da yalnız lehineyse geçer.
- **Diğer bileşenler:** **Proje**, **Ödev**, **Uygulama**, **Kısa Sınav** kartları da aynı **Sınav işlemleri** menüsüyle çalışır. Ağırlıkları değerlendirme planında verirsiniz.
- **Proje notu içe aktarma:** Proje için sınav oluşturmak yerine notları Excel ile yüklemek isterseniz Not Düzenleme adımındaki **Proje Notları Yükle**'yi kullanın (Bölüm 7, Adım 4). Proje sınavı yoksa Excel ile yüklenen en güncel proje notu kullanılır.

![Bütünleme ve diğer bileşenler](gorseller/hoca-06-diger-bilesenler.png)

## 10. Sınav analizi ve yapay zekâ değerlendirmesi

Tamamlanan sınavın **Sınav işlemleri → Analiz** seçeneği **Sınav Başarı Analiz Raporu**'nu açar. Raporda öğrenci sayıları, ortalama, medyan, standart sapma, geçme oranı, puan dağılımı, harf notu dağılımı, soru başarısı, şık dağılımı ve öğrenme çıktısı başarıları yer alır. Üstteki **Yazdır**, **PDF İndir**, **Excel İndir** ve **Word İndir** düğmeleriyle raporu alırsınız; **Öğrenci Performans İncelemesi** kutusundan bir öğrencinin soru bazlı cevaplarına bakabilirsiniz.

![Sınav analizi](gorseller/hoca-23-sinav-analizi.png)

**Değerlendirme ve İyileştirme Önerileri** kartı, raporun yorum metnini yönetir. Akış **taslak → düzenle → onayla** biçimindedir:

1. **Yapay Zekâ ile Taslak Oluştur**'a basın. Kısa bir bilgilendirme penceresi çıkar: sınavın toplu istatistikleri ve varsa onaylı soru metinleri Google Gemini'ye gönderilir; öğrenci ve öğretim elemanı bilgisi gönderilmez; taslak yalnızca bir öneridir. **Onayla ve Taslak Oluştur** ile devam edin.
2. Taslak metni gelir ve "Bu metin yapay zekâ taslağıdır" uyarısı görünür. Metni okuyup **düzenleyin**; sayıları analiz tablolarıyla karşılaştırın.
3. **Onayla ve Kaydet**'e basın. Yalnız onayladığınız metin rapora girer; onaylanmamış taslak asla rapora girmez.
4. Yapay zekâ kullanmak istemezseniz **Kendim Yazacağım**'ı seçip metni elle yazın ve **Onayla ve Kaydet**'e basın. Kaydedilmiş metni sonradan **Düzenle** ile değiştirebilirsiniz.

![Değerlendirme metni](gorseller/hoca-24-yz-degerlendirme.png)

![Metni düzenleme ve onaylama](gorseller/hoca-25-yz-degerlendirme-duzenle.png)

## 11. Örnek kâğıtlar

Analiz raporundaki **Örnek Kâğıtlar** düğmesi, sınavın en yüksek, ortanca ve en düşük puanlı öğrencilerinin cevap kâğıtlarını soru soru gösterir (akreditasyon dosyaları için).

1. **Her gruptan öğrenci sayısı** seçiminden 1–10 arası bir sayı seçin.
2. Her öğrenci için kitapçık, nihai not ve soru bazlı **Öğrenci Cevabı / Doğru Cevap / Puan** tablosu görünür.
3. **Kimlik bilgilerini gizle** seçeneği indirilen dosyalarda öğrenci adı ve numarasını gizler (ekranda kimlik bilgileri görünmeye devam eder).
4. **PDF İndir**, **Excel İndir**, **Word İndir** ya da **Optik Görünümlü PDF** ile kaydedin. Optik Görünümlü PDF, kâğıdı optik form görünümünde üretir.

![Örnek kâğıtlar](gorseller/hoca-26-ornek-kagitlar.png)

## 12. Dönem değerlendirmesi ve yapay zekâ dönem değerlendirmesi

Vize ile Final (ya da Bütünleme) tamamlanınca ders sayfasındaki **Dönem Değerlendirme** kartı açılır ve **Dönem Analiz Raporu** görüntülenir. Rapor ağırlıklı ortalamayı, geçme oranını, bileşen ortalamalarını, harf notu dağılımını ve öğrenci listesini içerir. **Dönemleri Karşılaştır** ile önceki dönemlerle kıyaslayabilir, **PDF İndir / Excel İndir / Word İndir** ile raporu kaydedebilirsiniz. **Öğrenci Raporu**, **Öğrenme Çıktısı Raporu** ve **Ders Değerlendirme Dosyası** bağlantıları da bu sayfadadır.

![Dönem değerlendirmesi](gorseller/hoca-27-donem-degerlendirmesi.png)

Sayfanın altındaki **Dönem Değerlendirmesi ve İyileştirme Önerileri** kartı, sınav değerlendirmesiyle aynı akışla çalışır: **Yapay Zekâ ile Taslak Oluştur → düzenle → Onayla ve Kaydet** ya da **Kendim Yazacağım**. Onaylı metin dönem raporuna eklenir.

![Dönem değerlendirme metni](gorseller/hoca-28-yz-donem-degerlendirmesi.png)

## 13. Bölüm Başkanlığına gönderme, geri çekme, revizyon

Dönem değerlendirmesi hazır olduğunda raporu Bölüm Başkanlığı'na gönderirsiniz; yalnız dersin sorumlusu gönderebilir.

1. Ders sayfasında **Bölüm başkanlığı raporu: Taslak** satırındaki **Bölüm Başkanlığına Gönder** düğmesine basın ve onaylayın.
2. Durum **Gönderildi** olur (gönderim tarihiyle). Ders salt okunur hale gelir; Bölüm Başkanı raporu görür.
3. **Geri çekme:** Hata fark ederseniz **Geri Çek**'e basıp onaylayın. Rapor taslağa döner ve dersi yeniden düzenleyebilirsiniz; düzenledikten sonra yeniden gönderin.
4. **Revizyon:** Bölüm Başkanı **Revizyon İste** derse durum **Revizyon İstendi** olur ve gerekçe ders sayfasında görünür. Gerekli düzeltmeleri yapıp raporu yeniden gönderin.
5. **Kabul:** Bölüm Başkanı **Kabul Et**'tiğinde durum **Kabul Edildi** olur; kabul edilmiş rapor geri çekilemez. Değişiklik gerekiyorsa Bölüm Başkanı'ndan revizyon isteyin.

![Gönderme düğmesi](gorseller/hoca-29-rapor-gonder.png)

![Gönderilmiş rapor](gorseller/hoca-30-gonderildi.png)

![Geri çekilmiş rapor](gorseller/hoca-03-geri-cekildi.png)

> Dönem değerlendirmesi hazır değilse (ör. Final tamamlanmamışsa) sistem "Eksik bileşenler: …" iletisiyle gönderimi reddeder.

## 14. İşlem Kayıtlarım

Üst menüdeki **İşlem Kayıtlarım**, kendi işlemlerinizi ve sorumlusu olduğunuz derslerde atadığınız yardımcıların işlemlerini listeler. **Başlangıç tarihi**, **Bitiş tarihi** ve **İşlem** süzgeçlerini kullanın; **PDF İndir** ile kaydedin.

![İşlem Kayıtlarım](gorseller/hoca-31-islem-kayitlarim.png)

## 15. Tanıtım turu

İlk girişte kısa bir tanıtım turu açılır. **İleri/Geri** ile ilerleyin, **Atla** ile geçin ya da **Bir daha gösterme** kutusunu işaretleyin. Sayfa turları ilgili sayfayı ilk açtığınızda başlar; sağ üstteki **?** (Yardım ve turlar) menüsünden istediğiniz zaman yeniden açabilirsiniz.

![Tanıtım turu](gorseller/ortak-04-tanitim-turu.png)

## 16. Sık sorulanlar

**Şifremi unuttum.**
Giriş ekranındaki **Şifremi unuttum** bağlantısından e-posta adresinizle talep oluşturun. Talebi Bölüm Başkanlığı ya da Dekanlık onaylar ve size yeni bir geçici şifre iletir.

![Şifremi unuttum](gorseller/ortak-02-sifremi-unuttum.png)

**Geçici şifre nedir?**
Hesap açılırken ya da şifre sıfırlanırken verilen başlangıç şifresidir. İlk girişte kendi şifrenizi belirlemeniz zorunludur.

**"Bu derste salt okunur erişiminiz var" ya da "Rapor … gönderildi" şeridi neden görünüyor?**
Ders salt okunurdur çünkü (a) rapor Bölüm Başkanlığı'na gönderilmiştir, (b) dönem kapanmış ya da arşivlenmiştir ya da (c) bu derste yazma yetkiniz yoktur. (a) için raporu **Geri Çek**in; (b) için not düzeltmesini gerekçeyle yapın; (c) için dersin sorumlusuna başvurun.

**Yapay zekâ hata verdi ya da "yapılandırılmamış" diyor.**
Yapay zekâ yalnız öneri üretir; zorunlu değildir. Sınav değerlendirmesi, dönem değerlendirmesi ve öğrenme çıktısı eşleştirmesini **Kendim Yazacağım** ya da elle işaretlemeyle yapabilirsiniz. Hata geçici olabilir; biraz sonra yeniden deneyin. Sürerse Sistem Yöneticisi'ne bildirin; o, **Teknik Ayarlar** sayfasından bağlantıyı test eder.

**Optik dosyam okunmadı.**
Seçtiğiniz **Optik Form Şablonu**nun sınavınızdaki optik formla aynı olduğundan emin olun. Hata mesajı sorunlu satırı gösterir. Şablon eksikse Dekanlık'tan yeni şablon isteyin.

**Öğrenci eşleşmedi.**
Eşleştirme adımında numara farkları için öneri çıkar; öneriyi onaylayın ya da elle eşleştirin. Sınava girmeyenler için **Girmedi** işaretini kullanın.

**Yanlış girdiğim notu nasıl düzeltirim?**
Not Düzenleme adımında ilgili **Nihai Not** kutusunu değiştirip **Kaydet**'e basın ve gerekçe yazın. Düzeltme denetim kaydına işlenir.

**Raporu gönderdim ama bir şeyi değiştirmem gerekiyor.**
**Geri Çek**'e basın, düzenlemeyi yapın ve yeniden gönderin. Rapor kabul edilmişse Bölüm Başkanı'ndan **Revizyon İste** ile açmasını isteyin.
