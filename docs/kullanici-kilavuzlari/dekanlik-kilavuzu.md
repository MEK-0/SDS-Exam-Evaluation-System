---
baslik: Dekanlık Kullanıcı Kılavuzu
rol: Dekanlık
---

## 1. Bu rol neler yapabilir, neler yapamaz?

Dekanlık, fakültenin akademik yapısını ve değerlendirme kurallarını yönetir; tüm bölümlerin ders raporlarını izler.

| Yapabilir | Yapamaz |
| --- | --- |
| Akademik yıl ve dönem oluşturmak; dönemi kapatmak ve arşivlemek | Hesap açmak (Dekan ve Bölüm Başkanı hesaplarını Sistem Yöneticisi açar) |
| Bölüm oluşturmak, adını değiştirmek, bölüm başkanı atamak ve kaldırmak; başka bir kullanıcıya dekanlık vermek ya da almak | Bologna verisi içe aktarmak, ders açmak (Bölüm Başkanlığı yapar) |
| Not politikasını (harf alt sınırları, Vize/Final ağırlıkları, bütünleme kuralı) yeni sürüm olarak kaydetmek | Bir dersin sınavını, notunu ya da raporunu değiştirmek |
| Optik form şablonlarını görmek, kopyalamak ve yönetmek | Bölüm Başkanı adına raporu kabul etmek ya da revizyon istemek |
| Bölüm Değerlendirmesi ekranında gönderilen raporları izlemek; PDF ve ZIP indirmek | Yapay zekâ ayarlarını değiştirmek (Sistem Yöneticisi görür) |
| Fakülte ve bölüm raporlarını PDF, Excel ve Word olarak indirmek | |
| Denetim Kaydı'nı incelemek ve PDF indirmek | |

Fakülte ve bölüm raporları öğrenci kimliği içermez.

## 2. Sisteme giriş ve şifre değiştirme

1. **https://sds-selcuk.duckdns.org** adresini açın.
2. **E-posta** ve **Şifre** alanlarını doldurup **Giriş Yap**'a basın. İlk girişte Sistem Yöneticisi'nin ilettiği geçici şifreyi kullanırsınız.

![Giriş ekranı](gorseller/ortak-01-giris.png)

3. İlk girişte şifre değiştirme sayfası açılır; yeni şifrenizi belirleyip **Şifreyi güncelle**'ye basın.

![Şifre değiştirme](gorseller/ortak-03-sifre-degistir.png)

4. Giriş sonrası **Yönetim Paneli** açılır. Üst menüde **Ders Panosu**, **Soru Bankası**, **Bölüm Değerlendirmesi**, **Kurum Raporları** ve **Yönetim Paneli** bağlantıları bulunur.

![Yönetim paneli](gorseller/dekan-01-yonetim-paneli.png)

Yönetim Paneli'nin sekmeleri: **Şifre Sıfırlama**, **Kullanıcı İşlemleri**, **Notlandırma Yönetmeliği**, **Optik Form Ayarları**, **Bölümler ve Dönemler** ve **Denetim Kaydı**.

## 3. Bölüm oluşturma ve bölüm başkanı atama

Bölüm başkanı atanmadan bir bölümde Bologna içe aktarma ve ders oluşturma yapılamaz; bu yüzden önce bölümü oluşturun, sonra başkanı atayın.

1. **Yönetim Paneli → Bölümler ve Dönemler** sekmesini açın.
2. **Yeni bölüm adı** alanına bölümün adını yazıp **Bölüm Oluştur**'a basın. Var olan bir bölümün adını değiştirmek için bölümün **Bölüm adı** alanını düzenleyip **Yeniden Adlandır**'a basın.

![Bölüm oluşturma](gorseller/dekan-02-bolum-olusturma.png)

3. Bölüm kartında **Bölüm başkanı ata** listesinden kullanıcıyı seçin ve **Başkan Ata**'ya basın. Başkan hesabını önce Sistem Yöneticisi açmış olmalıdır. Atamayı geri almak için başkanın yanındaki **Başkanlığı Kaldır** düğmesini kullanın.

![Bölüm başkanı atama](gorseller/dekan-03-bolum-baskani-atama.png)

## 4. Akademik yıl ve dönem: açma, kapatma, arşivleme

Dönemler **Açık → Kapalı → Arşiv** sırasıyla ilerler.

1. **Bölümler ve Dönemler** sekmesinin altındaki **Akademik Yıllar ve Dönemler** bölümüne inin.
2. **Yeni akademik yıl** alanına yılı (ör. 2027-2028) yazıp **Yıl Oluştur**'a basın.
3. **Akademik yıl** ve **Dönem** (Güz/Bahar) listelerini seçip **Dönem Oluştur**'a basın.

![Dönem yönetimi](gorseller/dekan-04-donem-yonetimi.png)

4. Dönemi kapatmak için **Kapalı Yap**'a basın. Açılan pencere kapatma öncesi durumu özetler: raporu gönderilmemiş dersler uyarı olarak listelenir (kapatmayı engellemez); değerlendirme bileşeni eksik dersler "Eksik veri" durumuyla sabitlenir. Eksik veriyle sabitlenecek ders varsa onay kutusunu işaretlemeniz gerekir. **Dönemi Kapat** ile işlemi tamamlayın; vazgeçmek için **Vazgeç**'e basın.

![Dönem kapatma onayı](gorseller/dekan-05-donem-kapatma-onayi.png)

5. Kapalı dönem **Arşiv**'e alınabilir. Kapalı ve arşivlenmiş dönemlerde dersler salt okunurdur; yalnız gerekçeli not düzeltmesi yapılabilir.

> Dönem kapatma derslerin sonuçlarını sabitler. Raporu gönderilmemiş ders varsa kapatmadan önce Bölüm Başkanlığı ile görüşmeniz önerilir.

## 5. Not politikası ve harf notları

1. **Yönetim Paneli → Notlandırma Yönetmeliği** sekmesini açın.
2. **Harf alt sınırları** bölümünde AA, BA, BB, CB, CC ve DC alt sınırlarını girin. DC'nin altı FF sayılır.
3. **Sınav Ağırlıkları** bölümünde **Vize Ağırlığı** ile **Final Ağırlığı**'nı girin; toplamları 100 olmalıdır. Bütünleme, finalin yerini alır ve aynı ağırlığa sahiptir.
4. **Yürürlük dönemi**ni seçin (varsayılan: en erken açık dönem) ve **Bütünleme politikası**nı belirleyin: "finalin yerine geçer" ya da "yalnız finalden yüksekse geçer".
5. **Öğrenme çıktısı başarı eşiği (%)**'ni girin; başarı oranı bu eşiğin altında kalan çıktılar raporlarda "Düşük" sayılır.
6. **Gerekçe** alanını doldurup **Kaydet**'e basın. Gerekçeye öğrenci adı ya da numarası yazmayın.

![Not politikası](gorseller/dekan-06-not-politikasi.png)

Kaydetmek mevcut kuralı değiştirmez, **yeni bir sürüm** oluşturur; kapalı ve arşivlenmiş dönemler etkilenmez. Önceki sürümler sayfanın altındaki **Sürüm geçmişi** tablosunda (yürürlük, ağırlıklar, tarih, kaydeden, gerekçe) listelenir. Öğretim elemanları ders bazında Vize/Final ağırlığını kendi değerlendirme planlarında belirleyebilir; plan yoksa bu fakülte kuralı kullanılır.

## 6. Optik form şablonları

1. **Yönetim Paneli → Optik Form Ayarları** sekmesini açın.
2. **Kayıtlı formlar** listesinde fakültenin kullanabileceği şablonlar görünür; aktif form işaretlidir.
3. Sistem varsayılanı şablonlar değiştirilemez. Değiştirmek için şablonu **Kopyala** ile fakülteniz altına kopyalayın ve kopyayı düzenleyin.
4. Düzenlerken **Canlı önizleme**ye örnek bir optik satırı yapıştırın: satırın hangi kısmının hangi alana (öğrenci no, sınav türü, ad soyad, kitapçık, cevaplar) düştüğü anında görünür. Alanların başlangıç ve bitiş sütunları 1'den başlar ve bitiş dahildir.
5. Her kayıt yeni bir sürüm oluşturur; önceki sürümler korunur.

![Optik şablonlar](gorseller/dekan-07-optik-sablonlar.png)

## 7. Bölüm Değerlendirmesi: gönderilen raporlar, PDF ve ZIP

1. Üst menüden **Bölüm Değerlendirmesi**'ni açın.
2. **Bölüm** ve **Dönem** listelerinden bölümü ve dönemi seçin.
3. Tabloda her ders için öğretim elemanı, **Rapor** durumu (Taslak, Gönderildi, Revizyon İstendi, Kabul Edildi), değerlendirme durumu, ortalama ve başarı yüzdesi görünür. **Rapor durumu** süzgeciyle listeyi daraltabilirsiniz.
4. Satırdaki **Görüntüle** ile dönem değerlendirmesini inceleyin, **PDF İndir** ile dersin raporunu indirin. Rapor gönderilmemiş derslerde PDF düğmesi kapalıdır.
5. Bölümün tüm raporlarını tek dosyada almak için sayfanın sağ üstündeki **Tümünü İndir (ZIP)** düğmesini kullanın.

![Bölüm Değerlendirmesi](gorseller/dekan-08-bolum-degerlendirmesi.png)

> Raporu **kabul etme** ve **revizyon isteme** yetkisi dersin bölümünün başkanındadır; Dekanlık raporları izler ve indirir.

## 8. Fakülte raporları

1. Üst menüden **Kurum Raporları**'nı açın.
2. **Rapor** listesinden fakülte raporunu ya da bir bölüm raporunu, **Dönem** listesinden dönemi seçin.
3. Özet kartları (ders sayısı, değerlendirmesi tamamlanan ders, öğrenci kaydı, ortalama, geçme oranı) ve bölüm tablosu görünür. Üstte "x/y ders gönderildi" bilgisi raporu gönderilen ders sayısını verir.
4. **PDF İndir**, **Excel İndir** ya da **Word İndir** ile raporu kaydedin.

![Fakülte raporları](gorseller/dekan-09-fakulte-raporlari.png)

## 9. Denetim Kaydı (loglar) ve PDF

1. **Yönetim Paneli → Denetim Kaydı** sekmesini açın.
2. **Başlangıç tarihi**, **Bitiş tarihi** ve **İşlem** süzgeçleriyle kayıtları daraltın.
3. **PDF İndir** ile görünen kayıtları PDF olarak kaydedin.

![Denetim kaydı](gorseller/dekan-10-denetim-kaydi.png)

Kayıtlar kapsamınızdaki işlemleri (kullanıcı, rol, ders, rapor gönderme, dönem durumu, not düzeltme vb.) kim, ne zaman yaptı bilgisiyle gösterir; izin verilen işlemler gerekçeyle geri alınabilir.

## 10. Tanıtım turu

İlk girişte rolünüze özel kısa bir tanıtım turu açılır. **Atla** ile geçebilir, **Bir daha gösterme** ile kapatabilir; sağ üstteki **?** (Yardım ve turlar) menüsünden yeniden açabilirsiniz.

![Tanıtım turu](gorseller/ortak-04-tanitim-turu.png)

## 11. Sık sorulanlar

**Şifremi unuttum.**
Giriş ekranındaki **Şifremi unuttum** bağlantısından talep oluşturun; Yönetim Paneli'ndeki **Şifre Sıfırlama** sekmesi öğretim elemanlarının taleplerini listeler. Kendi şifrenizi Sistem Yöneticisi sıfırlar.

**Geçici şifre nedir?**
Hesap açılırken ya da şifre sıfırlanırken üretilen başlangıç şifresidir. İlk girişte kendi şifrenizi belirlemeniz zorunludur.

**Neden "Bu derste salt okunur erişiminiz var" şeridi görüyorum?**
Dekanlık ders içeriğini yalnız izler. Şerit, o derste yazma yetkinizin olmadığını belirtir; düzenleme dersin sorumlusu ve yardımcılarına aittir. Rapor gönderilmiş, dönem kapanmış ya da arşivlenmiş derslerde de içerik salt okunurdur.

**Bir bölümde ders açılamıyor.**
O bölüme henüz bölüm başkanı atanmamış olabilir. **Bölümler ve Dönemler** sekmesinden **Başkan Ata**'yı kullanın.

**Yapay zekâ metni hata verdi.**
Yapay zekâ yalnız öneri üretir. Hata, anahtarın tanımlı olmaması ya da geçici bir bağlantı sorunu olabilir; Sistem Yöneticisi **Teknik Ayarlar**'dan bağlantıyı test edebilir. Metin her durumda öğretim elemanı tarafından elle de yazılabilir.

**Dönemi yanlışlıkla kapattım.**
Kapalı bir dönemin sonuçları sabitlenir. Düzeltme gerekiyorsa ilgili öğretim elemanı gerekçeli not düzeltmesi yapar; bu işlem denetim kaydına yazılır.
