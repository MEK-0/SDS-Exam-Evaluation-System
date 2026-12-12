---
baslik: Bölüm Başkanlığı Kullanıcı Kılavuzu
rol: Bölüm Başkanlığı
---

## 1. Bu rol neler yapabilir, neler yapamaz?

Bölüm Başkanlığı, kendi bölümünün ders kataloğunu, koordinatör hesaplarını, dönemin derslerini ve öğretim elemanı atamalarını yönetir; öğretim elemanlarının gönderdiği ders raporlarını inceler.

| Yapabilir | Yapamaz |
| --- | --- |
| Bologna verisini canlı sistemden ya da JSON/Excel dosyasından içe aktarmak | Akademik yıl ve dönem açmak, kapatmak (Dekanlık yapar) |
| Koordinatör (öğretim elemanı) hesaplarını toplu açmak | Bölüm oluşturmak, bölüm başkanı atamak |
| Dönemin derslerini açmak; derse sorumlu öğretim elemanı atamak | Not politikasını ve optik şablonları değiştirmek |
| Bölüm Değerlendirmesi'nde gönderilen raporları incelemek, **Kabul Et** ya da **Revizyon İste** | Öğretim elemanının sınavını, notunu ya da raporunu kendisi düzenlemek |
| Rapor PDF/ZIP indirmek; Kurum Raporları'nı görmek | Başka bölümün verisini görmek |
| Denetim Kaydı'nı incelemek ve PDF indirmek | Hesap şifresi sıfırlamak (Dekan/Bölüm Başkanı için Sistem Yöneticisi) |

## 2. Sisteme giriş ve şifre değiştirme

1. **https://sds-selcuk.duckdns.org** adresini açın, **E-posta** ve **Şifre** alanlarını doldurup **Giriş Yap**'a basın.

![Giriş ekranı](gorseller/ortak-01-giris.png)

2. İlk girişte geçici şifrenizi değiştirmeniz istenir; yeni şifrenizi belirleyip **Şifreyi güncelle**'ye basın.

![Şifre değiştirme](gorseller/ortak-03-sifre-degistir.png)

3. Giriş sonrası **Ders Panosu**, bölümünüzün açık dönemdeki derslerini gösterir. Gönderilmiş ve henüz incelenmemiş rapor varsa sayfanın üstünde **İnceleme bekleyen rapor: N** uyarısı ve **Bölüm Değerlendirmesi sayfasına git** bağlantısı çıkar. Sağ altta **Yeni Ders Ekle** düğmesi bulunur.

![Ders panosu](gorseller/baskan-01-pano.png)

## 3. Bologna içe aktarma

**Yönetim Paneli → Bologna İçe Aktarma** sayfası üç adımdan oluşur: (1) Bologna verisini içe aktar, (2) koordinatör hesapları, (3) dönemin derslerini aç. Üstte **Bölüm** listesinden bölümünüzü seçin.

![Bologna içe aktarma](gorseller/baskan-02-bologna.png)

**Canlı içe aktarma:** **Bologna'dan Getir** düğmesi Bologna sisteminden güncel ders ve öğrenme çıktısı verisini çeker.

**Dosyadan içe aktarma:** **Dosya Yükle (.json, .xlsx)** ile hazır bir JSON ya da Excel dosyası seçin. Excel için örnek biçimi **Excel Şablonunu İndir** düğmesinden alabilirsiniz.

Her iki yolda da sistem önce **farkları gösterir**; siz onaylamadan katalog değişmez:

1. Kaynak, veri tarihi, kaynaktaki ders sayısı ve değişmeyen ders sayısı özetlenir.
2. Değişen derslerin yanındaki **Ayrıntıları göster** ile eski ve yeni değerleri karşılaştırın.
3. Uygulamak istediğiniz dersleri işaretleyin (**Tümünü seç** ile hepsini) ve **Seçilenleri Uygula**'ya basın.

![Fark önizlemesi](gorseller/baskan-03-bologna-onizleme.png)

## 4. Koordinatör hesapları

Bologna'daki ders koordinatörlerinden sistemde hesabı olmayanlar listelenir ("22 koordinatörün hesabı yok" gibi).

1. Sayfadaki **2. Koordinatör hesapları** bölümüne inin.
2. Listeyi (ad, e-posta, koordinatörü olduğu dersler) gözden geçirin. Listenin üstündeki **Öğretim elemanı hesabı oluştur** kutusunu işaretleyerek seçimi etkinleştirin; hepsi işaretli gelir, hesabını açmak istemediklerinizin işaretini kaldırın.
3. Listenin altındaki **Hesapları Oluştur (N)** düğmesine basın (N, işaretli koordinatör sayısıdır).
4. Her hesap için **geçici şifre** bir kez gösterilir. Şifreleri kopyalayıp öğretim elemanlarına iletin ve **Şifreleri Kapat**'a basın; kapatınca şifreler bir daha gösterilmez.

![Koordinatör hesapları](gorseller/baskan-04-koordinator-hesaplari.png)

> Dersleri açmadan **önce** hesapları oluşturun. Hesapsız koordinatörün dersi sorumlusuz açılır ve dersi yeniden toplu açmak atama yapmaz.

## 5. Dönemin derslerini açma

1. Aynı sayfada **3. Dönemin derslerini aç** bölümüne inin.
2. **Dönem** listesinden açık dönemi seçin (açık dönemi Dekanlık tanımlar).
3. **Dönemin Derslerini Aç**'a basın ve onaylayın. Dönemin mevsimine uyan aktif katalog dersleri açılır; daha önce açılmış olanlar atlanır. Sonuç özeti açılan ve atlanan ders sayısını verir.

![Dönemin derslerini açma](gorseller/baskan-05-donem-dersleri.png)

Tek bir dersi elle açmak için **Ders Panosu**'ndaki **Yeni Ders Ekle** düğmesini kullanın.

## 6. Ders–öğretim elemanı eşleştirme

1. **Ders Panosu → Yeni Ders Ekle** penceresini açın.
2. Sırasıyla **Bölüm**, **Katalog Dersi** (üstteki **Katalog Dersinde Ara** kutusuyla ders kodu ya da adıyla arayabilirsiniz) ve **Dönem**'i seçin.
3. **Sorumlu Öğretim Elemanı** listesinden dersin sorumlusunu seçin. "Atama yapma (sorumlusuz aç)" seçeneği dersi sorumlusuz açar.
4. **Dersi Oluştur**'a basın.

![Yeni ders ekleme](gorseller/baskan-06-yeni-ders.png)

Bir dersin sayfasındaki **Yardımcılar** bölümü dersin sorumlusunu ve yardımcılarını gösterir. Yardımcıları dersin sorumlusu atar; Bölüm Başkanlığı bu listeyi izler.

![Ders sayfası: sorumlu ve yardımcılar](gorseller/baskan-07-ders-hoca-eslestirme.png)

## 7. Bölüm Değerlendirmesi: raporları inceleme

1. Üst menüden **Bölüm Değerlendirmesi**'ni açın (ya da panodaki **İnceleme bekleyen rapor** bağlantısını kullanın).
2. **Dönem** ve **Rapor durumu** (Tümü, Taslak, Gönderildi, Revizyon İstendi, Kabul Edildi) listeleriyle tabloyu daraltın.
3. Her satırda ders, öğretim elemanı, rapor durumu (gönderim tarihiyle), değerlendirme durumu, ortalama ve başarı yüzdesi görünür.
4. **Görüntüle** ile dönem değerlendirmesini açıp inceleyin; **PDF İndir** ile dersin raporunu alın.
5. Durumu **Gönderildi** olan bir rapor için iki seçenek vardır:
   - **Kabul Et:** Rapor "Kabul Edildi" olur ve öğretim elemanı artık geri çekemez.
   - **Revizyon İste:** Açılan pencereye **Revizyon gerekçesi**ni yazın (öğrenci adı ya da numarası yazmayın) ve **Revizyon İste**'ye basın. Öğretim elemanı gerekçeyi görür; rapor yeniden düzenlenebilir hale gelir.

![Bölüm Değerlendirmesi](gorseller/baskan-08-bolum-degerlendirmesi.png)

![Revizyon isteme penceresi](gorseller/baskan-09-revizyon-iste.png)

Bölümün tüm raporlarını **Tümünü İndir (ZIP)** ile tek dosyada alabilirsiniz. **İnceleme bekleyen rapor** sayacı, panoda gönderilmiş ama henüz kabul edilmemiş ya da revizyon istenmemiş raporların sayısını verir.

## 8. Raporlar ve loglar

- **Kurum Raporları:** Üst menüden açılır; bölüm ve fakülte düzeyinde özet raporları dönem seçerek PDF, Excel ya da Word olarak indirirsiniz. Raporlar öğrenci kimliği içermez.
- **Denetim Kaydı:** **Yönetim Paneli → Denetim Kaydı** sekmesinde tarih ve işlem süzgeçleriyle kayıtları izler, **PDF İndir** ile kaydedersiniz. Rapor gönderme, geri çekme, revizyon isteme ve kabul işlemleri burada görünür.

![Denetim kaydı](gorseller/baskan-10-denetim-kaydi.png)

## 9. Tanıtım turu

İlk girişte rolünüze özel kısa bir tur açılır. **Atla** ile geçebilir, **Bir daha gösterme** ile kapatabilir, sağ üstteki **?** (Yardım ve turlar) menüsünden yeniden açabilirsiniz.

![Tanıtım turu](gorseller/ortak-04-tanitim-turu.png)

## 10. Sık sorulanlar

**Şifremi unuttum.**
Giriş ekranındaki **Şifremi unuttum** bağlantısından talep oluşturun. Bölüm Başkanı şifresini Sistem Yöneticisi sıfırlar.

**Geçici şifre nedir?**
Hesap açılırken ya da şifre sıfırlanırken verilen başlangıç şifresidir; ilk girişte değiştirilmesi zorunludur. Öğretim elemanı geçici şifresini kaybederse Yönetim Paneli'nin **Şifre Sıfırlama** sekmesindeki talepleri onaylayarak yeni geçici şifre üretebilirsiniz.

**"Bu derste salt okunur erişiminiz var" şeridi neden çıkıyor?**
Bölüm Başkanlığı ders içeriğini inceler; sınav, not ve rapor içeriğini dersin sorumlusu ve yardımcıları yönetir. Şerit, o derste yazma yetkinizin olmadığını bildirir. Rapor gönderilmiş ya da dönem kapanmışsa öğretim elemanı için de içerik salt okunur olur.

**Bologna'dan Getir çalışmıyor.**
Bologna sitesine erişim geçici olarak kesilmiş olabilir. **Dosya Yükle** ile JSON ya da Excel dosyasını yükleyerek aynı işlemi yapabilirsiniz.

**Koordinatörün hesabı yokken dersleri açtım, ne olur?**
Ders sorumlusuz açılır ve dönemin derslerini yeniden toplu açmak daha önce açılmış derslere atama yapmaz. Bu yüzden her zaman önce koordinatör hesaplarını oluşturun, sonra dersleri açın.

**Yapay zekâ metni hata verdi, rapor etkilenir mi?**
Hayır. Yapay zekâ yalnız öneri üretir; öğretim elemanı metni kendisi yazabilir. Rapor, onaylanmış metinle birlikte gönderilir.

**Yeni ders ekleyemiyorum.**
Açık bir dönem yoktur ya da dönem kapanmıştır. Dönemi Dekanlık açar.
