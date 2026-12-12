---
baslik: Sistem Yöneticisi Kullanıcı Kılavuzu
rol: Sistem Yöneticisi
---

## 1. Bu rol neler yapabilir, neler yapamaz?

Sistem Yöneticisi, sistemin teknik tarafını yönetir. Akademik veriye (dersler, sınavlar, öğrenciler, notlar) **erişemez**; bu ayrım bilerek yapılmıştır.

| Yapabilir | Yapamaz |
| --- | --- |
| Dekan ve Bölüm Başkanı hesabı açmak | Ders, sınav, öğrenci ya da not görmek veya değiştirmek |
| Bir kullanıcıya dekanlık yetkisi vermek, almak | Bologna verisi içe aktarmak, ders açmak |
| Dekan ve Bölüm Başkanı için geçici şifre üretmek (şifre sıfırlama) | Not politikasını, optik şablonları ya da dönemleri yönetmek |
| Yapay zekâ ayarlarını görmek ve bağlantıyı test etmek | Öğretim elemanı hesabı açmak (bunu Bölüm Başkanlığı yapar) |
| Kullanıcı, rol ve ayar işlemlerinin sistem loglarını incelemek ve PDF olarak indirmek | Yapay zekâ anahtarını ekranda görmek (anahtar yalnız sunucu ortamında tutulur) |

## 2. Sisteme giriş ve şifre değiştirme

1. Tarayıcıdan canlı adrese gidin: **https://sds-selcuk.duckdns.org**
2. **E-posta** alanına kullanıcı adınızı, **Şifre** alanına size iletilen geçici şifreyi yazın ve **Giriş Yap** düğmesine basın.

![Giriş ekranı](gorseller/ortak-01-giris.png)

3. İlk girişte sistem sizi şifre değiştirme sayfasına yönlendirir. Mevcut (geçici) şifrenizi ve belirlediğiniz yeni şifreyi girip **Şifreyi güncelle** düğmesine basın. Şifreniz değişmeden başka sayfaları kullanamazsınız.

![Şifre değiştirme](gorseller/ortak-03-sifre-degistir.png)

4. Giriş başarılı olunca **Kullanıcılar** sayfası açılır. Üst menüde yalnız üç sayfa vardır: **Kullanıcılar**, **Teknik Ayarlar** ve **Sistem Logları**.

> Şifrenizi unutursanız giriş ekranındaki **Şifremi unuttum** bağlantısından talep oluşturabilirsiniz. Sistem Yöneticisi hesabının şifresini kurumun teknik ekibi sıfırlar; bu nedenle talebinizi ayrıca teknik ekibe de iletin.

![Şifremi unuttum](gorseller/ortak-02-sifremi-unuttum.png)

## 3. Dekan ve Bölüm Başkanı hesabı açma

1. Üst menüden **Kullanıcılar**'ı açın.
2. **Yeni Hesap Aç** kutusunda sırasıyla şunları doldurun:
   1. **Rol:** Dekan ya da Bölüm Başkanı.
   2. **Fakülte** (Bölüm Başkanı için ayrıca **Bölüm**).
   3. **Ad**, **Soyad** ve **E-posta (kullanıcı adı)**.
3. **Hesap Aç** düğmesine basın.
4. Ekranda **geçici şifre** bir kez gösterilir. Şifreyi kopyalayıp kullanıcıya güvenli bir yoldan iletin; pencere kapanınca şifre bir daha gösterilmez. Kullanıcı ilk girişte şifresini değiştirmek zorundadır.

![Hesap açma formu](gorseller/sistem-02-hesap-acma.png)

Sayfanın altındaki **Fakülte Dekanları** bölümünden mevcut bir kullanıcıya dekanlık yetkisi verebilir (**Dekan Ata**) ya da yetkiyi kaldırabilirsiniz (**Dekanlığı Kaldır**).

![Kullanıcılar sayfası](gorseller/sistem-01-kullanicilar.png)

> Bölüm başkanı **atamasını** Dekanlık yapar; Sistem Yöneticisi yalnız hesabı açar. Öğretim elemanı hesaplarını Bölüm Başkanlığı Bologna verisinden açar.

## 4. Şifre sıfırlama

1. **Kullanıcılar** sayfasında **Tüm Kullanıcılar** tablosunu bulun.
2. Şifresini sıfırlamak istediğiniz Dekan ya da Bölüm Başkanı satırında **Şifre Sıfırla** düğmesine basın.
3. Açılan pencerede yeni **geçici şifre** bir kez gösterilir. Kopyalayıp kullanıcıya iletin.
4. Kullanıcı bu şifreyle girdiğinde yeni şifre belirlemek zorunda kalır.

![Şifre Sıfırla düğmesi](gorseller/sistem-03-sifre-sifirla.png)

Her sıfırlama sistem loguna "Şifre sistem yöneticisi tarafından sıfırlandı" olarak yazılır.

## 5. Teknik ayarlar ve yapay zekâ bağlantı testi

1. Üst menüden **Teknik Ayarlar**'ı açın.
2. Sayfada yapay zekâ **sağlayıcısı**, **modeli**, **yedek modeli** ve **API anahtarı tanımlı mı?** bilgisi salt okunur görünür. Anahtarın kendisi hiçbir zaman gösterilmez.

![Teknik ayarlar](gorseller/sistem-04-teknik-ayarlar.png)

3. **Bağlantıyı Test Et** düğmesine basın. Sistem sağlayıcıya anlamsız tek kelimelik bir istek gönderir; öğrenci ya da ders verisi iletilmez. Sonuç (başarılı/başarısız, geçen süre ve ileti) sayfada görünür.

![Bağlantı testi sonucu](gorseller/sistem-05-baglanti-testi.png)

> API anahtarı tanımlı değilse test başarısız olur ve sistemdeki yapay zekâ düğmeleri öğretim elemanlarına "yapay zekâ yapılandırılmamış" iletisi gösterir. Anahtarı sunucu ortam değişkenlerine kurumun teknik ekibi ekler; bu ekrandan değiştirilemez.

## 6. Sistem logları

1. Üst menüden **Sistem Logları**'nı açın.
2. **Başlangıç tarihi**, **Bitiş tarihi** ve **İşlem** süzgeçleriyle kayıtları daraltın.
3. **PDF İndir** düğmesiyle görünen kayıtları PDF olarak kaydedin.

![Sistem logları](gorseller/sistem-06-loglar.png)

Loglar kullanıcı oluşturma, rol atama, şifre sıfırlama, giriş denemeleri ve yapay zekâ bağlantı testi gibi işlemleri; kimin, ne zaman yaptığını gösterir.

## 7. Tanıtım turu

Her kullanıcı ilk girişte kısa bir tanıtım turu görür. Turu **Atla** ile geçebilir ya da **Bir daha gösterme** kutusunu işaretleyerek kapatabilirsiniz. Sayfanın sağ üstündeki **?** (Yardım ve turlar) menüsünden turları istediğiniz zaman yeniden açabilirsiniz.

![Tanıtım turu](gorseller/ortak-04-tanitim-turu.png)

## 8. Sık sorulanlar

**Şifremi unuttum, ne yapmalıyım?**
Giriş ekranında **Şifremi unuttum** bağlantısından talep oluşturun ve kurumun teknik ekibinden şifrenizin sıfırlanmasını isteyin.

**Geçici şifre nedir, neden değiştirmek zorundayım?**
Hesap açılırken ya da şifre sıfırlanırken üretilen, tek kullanımlık başlangıç şifresidir. Güvenlik için ilk girişte kişinin kendi şifresini belirlemesi zorunludur.

**Geçici şifreyi kaybettim.**
Aynı kullanıcı için **Şifre Sıfırla** düğmesine yeniden basın; yeni bir geçici şifre üretilir.

**Neden ders, sınav ya da not göremiyorum?**
Sistem Yöneticisi akademik veriye erişemez. Akademik işlemler Dekanlık, Bölüm Başkanlığı ve öğretim elemanlarına aittir.

**Bağlantı testi başarısız oldu.**
"API anahtarı tanımlı mı?" alanı **Hayır** ise anahtar sunucuda tanımlı değildir. **Evet** ise sağlayıcı ağ erişimi ya da kota sorunu olabilir; bir süre sonra yeniden deneyin, sürerse teknik ekibe bildirin.

**Yapay zekâ çalışmazsa sistem durur mu?**
Hayır. Yapay zekâ yalnız öneri üretir; kapalıyken öğretim elemanları aynı metinleri kendileri yazabilir.
