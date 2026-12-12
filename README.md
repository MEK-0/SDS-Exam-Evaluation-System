# SDS — Sınav Değerlendirme Sistemi

**Canlı sistem:** https://sds-selcuk.duckdns.org

**Kullanıcı kılavuzları (PDF):**
[Sistem Yöneticisi](docs/kullanici-kilavuzlari/pdf/sistem-yoneticisi-kilavuzu.pdf) ·
[Dekanlık](docs/kullanici-kilavuzlari/pdf/dekanlik-kilavuzu.pdf) ·
[Bölüm Başkanlığı](docs/kullanici-kilavuzlari/pdf/bolum-baskanligi-kilavuzu.pdf) ·
[Öğretim Elemanı](docs/kullanici-kilavuzlari/pdf/ogretim-elemani-kilavuzu.pdf) ·
[Yardımcı Öğretim Elemanı](docs/kullanici-kilavuzlari/pdf/yardimci-ogretim-elemani-kilavuzu.pdf)

**Tanıtım videosu:** _bağlantı eklenecek_

SDS, Selçuk Üniversitesi bağlamında öğretim üyelerinin sınav değerlendirme süreçlerini yönetmesini kolaylaştırmak amacıyla geliştirilen web tabanlı bir yazılımdır.

## Temel özellikler

- Kullanıcı kimlik doğrulama
- Rol tabanlı yetkilendirme
- Akademik yıl ve ders yönetimi
- Sınav taslağı oluşturma
- Optik TXT dosyası içe aktarma
- XLSX sınıf listesi okuma
- Cevap anahtarı yönetimi
- Çoklu kitapçık desteği
- Kitapçıklar arasında soru eşleştirme
- Öğrenci ve optik kayıt eşleştirme (otomatik ve manuel)
- Otomatik puanlama, not düzenleme, bonus ve proje notu yükleme
- Açık uçlu sınav not girişi
- Öğrenme çıktısı ve soru ilişkilendirme
- Sınav başarı analizi ve dönem değerlendirme raporları
- Bologna ders ve öğrenme çıktısı içe aktarma, soru bankası, denetim kaydı
- Dönem kapatma ve arşivleme, dönem karşılaştırma; PDF, Excel ve Word raporları
- Yönetim paneli: kullanıcı ve ders ataması, şifre sıfırlama talepleri, notlandırma ve optik form ayarları

## Teknoloji yığını

- **Backend:** ASP.NET Core 8 Web API, Entity Framework Core, PostgreSQL 16, JWT, xUnit
- **Frontend:** React, TypeScript, Vite, Tailwind CSS, React Router, TanStack Query, Axios, Lucide React, Recharts, Vitest
- **Altyapı:** Docker Compose, Nginx, GitHub Actions

## Docker ile kurulum

Gereken tek araç Docker'dır (Compose eklentisiyle). Depo kökünde ortam dosyasını oluşturun:

```bash
cp .env.example .env
```

`.env` içinde en az şu değerleri doldurun:

| Değişken | Açıklama |
| --- | --- |
| `POSTGRES_PASSWORD` | Veritabanı parolası |
| `Jwt__Key` | En az 32 karakterlik rastgele anahtar |
| `Bootstrap__AdminUsername` | İlk Sistem Yöneticisi'nin e-posta biçimindeki kullanıcı adı |
| `Bootstrap__AdminPassword` | En az 12 karakterlik ilk şifre |

Rastgele değer için `openssl rand -hex 32` kullanabilirsiniz. Değerlerin içinde tırnak ve `$` karakteri kullanmayın. Ardından:

```bash
docker compose up --build -d --wait
```

Arayüz `http://127.0.0.1:8080` adresinde açılır (`SDS_WEB_BIND` ve `SDS_WEB_PORT` ile değiştirilir).

- Veritabanında hiç kullanıcı yoksa `Bootstrap__*` değerleriyle "Sistem Yöneticisi" hesabı oluşturulur. İlk girişte şifre değiştirmek zorunludur.
- İlk girişten sonra `Bootstrap__AdminUsername` ve `Bootstrap__AdminPassword` değerlerini `.env` dosyasından silin. Kullanıcı varken bu değerler yok sayılır. Sildikten sonra `docker compose up -d --wait` çalıştırın; aksi hâlde eski değerler çalışan API konteynerinin ortamında kalır.
- Kurulumda demo veri yoktur; yönetim panelinden akademik yıl, dönem, kullanıcı ve ders açılır.
- Boş, örnek ya da yer tutucu bir `Jwt__Key` ile API açılmaz.
- **Bu kurulumda HTTPS yoktur.** İnternete açmak için aşağıdaki "Canlıya Alma (AWS EC2)" bölümündeki üretim katmanını (`docker-compose.prod.yml`) kullanın.

Durdurmak için `docker compose down` kullanın; veritabanı ve yedekler volume'larda kalır. `down -v` volume'ları ve içindeki tüm veriyi siler. Güncellemek için kodu çekip `docker compose up --build -d --wait` komutunu yeniden çalıştırın.

## Yerel geliştirme

Gereksinimler: .NET 8 SDK, Node.js 24.15 veya üzeri, Docker.

```bash
cp .env.example .env
```

`.env` içinde `POSTGRES_PASSWORD`, `ConnectionStrings__SdsDatabase`, `Jwt__Key` ve üç `Seed__*Password` değerini doldurun. Bağlantı cümlesi `;` içerdiği için çift tırnak içine alınmalıdır. Yalnız veritabanını başlatın:

```bash
docker compose -f docker-compose.dev.yml up -d
```

API'yi Development ortamında çalıştırın (`launchSettings.json` bu ortamı seçer):

```bash
set -a
source .env
set +a
cd backend
dotnet run --project SDS.Api
```

Arayüzü ayrı bir terminalde çalıştırın:

```bash
cd frontend
npm ci
npm run dev
```

Arayüz `http://localhost:5173`, API sağlık kontrolü `http://localhost:5000/api/health` adresindedir. Hassas ayarları `.env` yerine .NET User Secrets ile de tanımlayabilirsiniz.

Geliştirme veritabanı ile Docker kurulumu ayrı volume kullanır; demo hesapları Docker kurulumuna taşınmaz.

## Demo hesapları

Demo verisi **yalnız Development ortamında** oluşturulur. Şifreler depoda tutulmaz; kendi `.env` dosyanızdaki değerlerden alınır.

| Kullanıcı adı | Rol | Şifrenin alındığı değişken |
| --- | --- | --- |
| `sysadmin@sds.local` | Sistem Yöneticisi | `Seed__SystemAdminPassword` (boşsa `Seed__AdminPassword`) |
| `admin@sds.local` | Dekanlık | `Seed__AdminPassword` |
| `admin.instructor@sds.local` | Öğretim elemanı (ders sorumlusu; dekanlık yetkisi yok) | `Seed__AdminInstructorPassword` |
| `department.head@sds.local` | Bölüm Başkanı | `Seed__AdminPassword` |
| `instructor@sds.local` | Ders sorumlusu | `Seed__InstructorPassword` |
| `assistant@sds.local` | Ders yardımcısı | `Seed__InstructorPassword` |

`Bologna__SnapshotPath` ile bir Bologna kopyası verilirse koordinatör hesapları da açılır. Geçici şifreleri `Credentials__PasswordFile` ile belirtilen, git dışında tutulması gereken dosyaya yazılır.

## Demo yığını ve sunum ekran turu

`scripts/demo-baslat.sh`, normal kurulumdan ayrı bir `sds-demo` yığını kurar (`http://127.0.0.1:8088`) ve herkese açık API üzerinden anonim demo verisi yükler: Bologna kataloğu, arşivlenmiş bir önceki dönem ve güncel dönemde tamamlanmış sınavlar. Parolalar ilk çalıştırmada üretilip git dışındaki `.demo/vars` dosyasına yazılır. `--sifirla` yalnız demo yığınının verisini silip yeniden kurar.

Betik, depoda bulunmayan `test-data/` altındaki yerel dosyaları ister: `bologna/bologna-bilgisayar-muhendisligi.json` ve `synthetic-exam-25/`. Betik önce `scripts/demo/anonimlestir.mjs` ile gerçek öğretim elemanı adlarını kurgusal adlarla değiştirip `test-data/bologna/bologna-demo-anonim.json` dosyasını üretir; demo verisi yalnız bu kopyadan yüklenir.

Demo yığınında Sistem Yöneticisi (`demo.yonetici@sds.local`), Dekan (`dekan@sds.local`) ve Bölüm Başkanı (`bolum.baskani@sds.local`) hesapları ile koordinatör öğretim elemanı hesapları (biri ilk derse yardımcı olarak atanmış) hazırdır; bir ders raporu "Gönderildi", diğerleri "Taslak" durumundadır. Şifreler `.demo/vars` içindedir.

```bash
scripts/demo-baslat.sh
cd frontend
npx playwright install chromium   # bir kez
npm run sunum-ekranlari           # video için: npm run sunum-ekranlari -- --video
```

Ekran görüntüleri ve indirilen raporlar git dışındaki `docs/sunum-ekranlari/` klasörüne yazılır.

### Kullanıcı kılavuzları

`docs/kullanici-kilavuzlari/` altında beş rol için (Sistem Yöneticisi, Dekanlık, Bölüm Başkanlığı, Öğretim Elemanı, Yardımcı Öğretim Elemanı) adım adım, ekran görüntülü Türkçe kılavuzlar bulunur: kaynak `*.md`, görseller `gorseller/`, PDF çıktıları `pdf/`. Görüntüler yalnız anonim demo verisinden alınır.

```bash
scripts/demo-baslat.sh --sifirla   # temiz demo verisi (ekran turu sınav oluşturduğu için her çalıştırmadan önce)
cd frontend
npm run kilavuz-ekranlari          # 1440x900 vurgulu ekran görüntüleri; tek rol için: -- --rol=hoca
npm run kilavuz-pdf                # A4, sayfa numaralı PDF'ler
```

Ekran turu, gerçek hoca adlarının hiçbirinin görüntüde bulunmadığını otomatik denetler (`test-data/bologna/bologna-bilgisayar-muhendisligi.json` varsa).

Sunum için yavaş ve görünür imleçli video: `npm run sunum-video` (`tur-yavas.webm`; `ffmpeg` kuruluysa ayrıca MP4). `npm run sunum-ekranlari` bu klasörü baştan oluşturduğu için videoyu ekran turundan sonra kaydedin.

## Yedekleme ve geri yükleme

### Docker kurulumu

Yığın çalışırken, depo kökünde:

```bash
scripts/yedek-al.sh                       # yedek volume içine yedek alır
scripts/yedek-al.sh <dizin>               # ayrıca yerel bir kopya yazar
scripts/geri-yukle.sh                     # volume içindeki yedekleri listeler
scripts/geri-yukle.sh <yedek-adı>         # onay için EVET ister
scripts/geri-yukle.sh <yerel-dosya-yolu>  # yerel kopyadan geri yükler
```

Yerel dosya yolundan geri yükleme, yalnız yedek volume içinde aynı adlı dosya yoksa çalışır (örneğin yeni bir makinede). Aynı ad volume içinde varsa, kopyanın bulunmadığı bir dizinden yalnız yedek adını verin. Yarım kalan bir denemenin dosyası volume içinde kalır; sonraki denemede de yalnız adını verin.

Geri yükleme önce mevcut verinin `sds-geri-yukleme-oncesi-*.dump` yedeğini alır, işlem sırasında `api` ve `web` servislerini durdurur. Yedek volume aynı makinededir; kalıcı güvence için yerel kopyayı başka bir yere de saklayın. Zamanlanmış yedek için bkz. "Canlıya Alma" bölümü (`scripts/yedek-zamanla.sh`). Yedekler kişisel veri içerir, erişimi sınırlayın.

### Migration öncesi otomatik yedek

Veritabanında uygulanmış migration varken bekleyen bir migration bulunursa API, uygulamadan önce `pg_dump` ile yedek alır. Yedek alınamazsa migration uygulanmaz ve açılış hata vererek durur. Boş veritabanında yedek alınmaz.

- Docker kurulumunda `pg_dump` API imajındadır ve yedekler yedek volume'una yazılır.
- Yerelde PostgreSQL 16 istemci araçları kurulu olmalıdır. `Backup__Directory` (varsayılan `backups/`) ve `Backup__PgDumpPath` ile ayarlanır.
- Parola komut satırına değil `PGPASSWORD` ortam değişkenine konur; `backups/` git'e girmez.

## Canlıya Alma (AWS EC2)

`docker-compose.yml` değişmeden kalır; `docker-compose.prod.yml` üzerine Caddy ekler (otomatik Let's Encrypt HTTPS) ve web portunu dışarı kapatır. Zincir: Caddy (80/443) → nginx (`web`) → API. Dışarıdan yalnız Caddy'ye erişilir.

### Önkoşullar

- AWS hesabı, bir alan adı ya da ücretsiz DuckDNS alt alan adı
- Compose v2.24.4 veya üstü (kurulum betiği güncel sürümü yükler; `ports: !reset` bunu gerektirir)

### Sunucu oluşturma

1. EC2 örneği: **t3.medium**, **Ubuntu Server 24.04 LTS**, bölge **Frankfurt (eu-central-1)**, **30 GB** gp3 disk.
2. **Elastic IP** ayırıp örneğe ilişkilendirin (IP yeniden başlatmada değişmesin).
3. Güvenlik grubu gelen kurallar: **22/tcp** (yalnız kendi IP'niz), **80/tcp** ve **443/tcp+udp** (herkes). Başka port açmayın; PostgreSQL ve API zaten dışarı yayımlanmaz.
4. SSH ile bağlanıp depoyu çekin: `git clone <depo-adresi> sds && cd sds`.

### Alan adı (DuckDNS)

1. duckdns.org'da bir alt alan adı oluşturun (örn. `okul-sds`) ve "current ip" alanına Elastic IP'yi yazın.
2. Alan adınız `okul-sds.duckdns.org` olur; `.env` içindeki `SDS_DOMAIN` değeri budur. DNS yayılmadan Caddy sertifika alamaz; `nslookup okul-sds.duckdns.org` Elastic IP'yi göstermelidir.

### Kurulum betiği, `.env` ve başlatma

```bash
sudo scripts/sunucu-kurulum.sh --gizli-uret   # Docker, 2 GB swap, ufw (22/80/443), .env oluşturur
nano .env                                     # SDS_DOMAIN, ACME_EMAIL, Bootstrap__AdminUsername, Bootstrap__AdminPassword
docker compose -f docker-compose.yml -f docker-compose.prod.yml up -d --build
```

- Betik tekrar çalıştırılabilir. `.env` yoksa `.env.example`'dan kopyalar ve doldurmanız için durur; `--gizli-uret` yalnız boş `POSTGRES_PASSWORD` ve `Jwt__Key` alanlarını `openssl rand` ile doldurur.
- Gemini değişkenleri (`Ai__Provider`, `Gemini__*`) boş bırakılabilir; yapay zekâ özellikleri kapalı kalır, sistem normal açılır.
- İlk build birkaç dakika sürer. Durum: `docker compose -f docker-compose.yml -f docker-compose.prod.yml ps`.
- `web` portu yayımlanmaz. Compose eski sürümse `ports: !reset` hata verir; bu durumda `.env` içinde `SDS_WEB_BIND=127.0.0.1` bırakın (web yalnız sunucu içinden erişilir) ve `docker-compose.prod.yml` içindeki `ports: !reset []` satırını silin.

### İlk giriş ve temiz kurulum sırası

Üretimde demo kullanıcı ve ders oluşmaz. İlk açılışta yalnız `Bootstrap__*` değerleriyle **Sistem Yöneticisi** oluşur ve ilk girişte şifre değiştirmek zorunludur. Sonra:

1. `https://<alan-adı>` adresinden Sistem Yöneticisi ile girin, şifreyi değiştirin; `.env` içindeki `Bootstrap__*` değerlerini silip compose komutunu yeniden çalıştırın.
2. Sistem Yöneticisi → **Dekan** hesabını oluşturur.
3. Dekan → **Bölüm Başkanı** hesabını oluşturur.
4. Bölüm Başkanı → **Bologna** içe aktarma (canlı kaynak erişilemezse JSON/Excel dosyasıyla).
5. Hocalar (öğretim elemanları) hesaplarını ve ders atamalarını tamamlar.

### Yedek, güncelleme, loglar

```bash
scripts/yedek-al.sh                 # elle yedek
scripts/yedek-zamanla.sh            # her gece 03:00 yedek; son 14 gece yedeği tutulur (günlük: yedek.log)
git pull && docker compose -f docker-compose.yml -f docker-compose.prod.yml up -d --build   # güncelleme
docker compose -f docker-compose.yml -f docker-compose.prod.yml logs -f --tail=200 api      # log (api, web, caddy, postgres)
```

Yedekler sunucudaki volume'dadır; kalıcı güvence için `scripts/yedek-al.sh <dizin>` ile alınan kopyaları sunucu dışına da saklayın. Gizli değerler yalnız sunucudaki `.env` dosyasında durur; depoya ve bu belgeye yazılmaz.

## Migration

API her ortamda açılışta bekleyen migration'ları uygular. Yeni migration üretmek için:

```bash
dotnet tool install --global dotnet-ef --version 8.0.11
cd backend
dotnet ef migrations add MigrationName --project SDS.Infrastructure --startup-project SDS.Api --output-dir Persistence/Migrations
```

## Kimlik sağlayıcı ve kurumsal girişin eklenmesi

Kimlik doğrulama `IIdentityProvider` (SDS.Application/Auth) arkasındadır; sağlayıcı yalnızca "bu kullanıcı kim?" sorusunu yanıtlar ve `AuthenticatedIdentity(UserId)` döner. Rol ve kapsam her zaman `RoleAssignment` ve `CourseStaff` kayıtlarından gelir, JWT üretimi `AuthService` içinde sağlayıcıdan bağımsızdır. Mevcut tek uygulama `LocalPasswordIdentityProvider`'dır (`User.AuthSource = Local`).

Kurumsal sağlayıcı eklemek için: `IIdentityProvider`'ı uygulayan yeni bir sınıf yazın (dış sistemden gelen kimliği `User.ExternalSubject` ile eşleyin ve `User.AuthSource` değerini genişletin), `DependencyInjection.cs` içindeki kaydı değiştirin ya da sağlayıcıları birleştiren bir sınıf kaydedin. Yetki kodunda değişiklik gerekmez.

## Mimari

Backend Clean Architecture yaklaşımını izler:

- `SDS.Domain`: Framework bağımsız varlıklar ve enum'lar
- `SDS.Application`: DTO'lar, servis arayüzleri ve saf hesaplayıcılar
- `SDS.Infrastructure`: EF Core, PostgreSQL, dosya ayrıştırıcıları, servisler ve rapor üretimi
- `SDS.Api`: HTTP endpoint'leri, kimlik doğrulama ve dependency injection composition
- `SDS.Tests`: Uygulama ve altyapı davranış testleri

Frontend özellik bazlı yapılandırılmıştır. Ortak arayüz `components`, özellik akışları `features`, API çağrıları `services` ve sorgu yönetimi `hooks` altında bulunur.

Docker kurulumunda Nginx derlenmiş arayüzü sunar ve `/api` isteklerini API konteynerine iletir; yalnız web portu yayımlanır. Ayrıntı: [`docs/architecture/ARCHITECTURE.md`](docs/architecture/ARCHITECTURE.md).

## Test ve doğrulama

```bash
dotnet build backend/SDS.sln
dotnet test backend/SDS.sln
cd frontend
npm run typecheck
npm test
npm run build
```

Testler PostgreSQL gerektirmez. GitHub Actions her pull request'te `backend` ve `frontend` kontrollerini çalıştırır.

## Geliştirme süreci

Proje, yapay zekâ kodlama ajanlarıyla, insan onayına dayalı turlar hâlinde geliştirilmektedir:

1. Her tur, test edilebilir kabul ölçütleri olan görev kartlarıyla planlanır; plan onaylanmadan işe başlanmaz.
2. Geliştirici ajanlar kodu testleriyle birlikte yazar; mevcut testler zayıflatılmaz.
3. Commit öncesinde build, test ve tip denetimi otomatik çalışır.
4. Tur sonunda ayrı ve salt okunur bir denetçi ajan değişiklikleri inceler.
5. Değişiklikler `main` dalına yalnız pull request ile ve proje sahibinin onayıyla girer.

Ajan yönergeleri ve çalışma notları bu depoya dahil edilmez.

## Lisans

Bu repository için henüz lisans dosyası tanımlanmamıştır.
