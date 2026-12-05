# SDS — Sınav Değerlendirme Sistemi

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
| `Bootstrap__AdminUsername` | İlk yöneticinin e-posta biçimindeki kullanıcı adı |
| `Bootstrap__AdminPassword` | En az 12 karakterlik ilk şifre |

Rastgele değer için `openssl rand -hex 32` kullanabilirsiniz. Değerlerin içinde tırnak ve `$` karakteri kullanmayın. Ardından:

```bash
docker compose up --build -d --wait
```

Arayüz `http://127.0.0.1:8080` adresinde açılır (`SDS_WEB_BIND` ve `SDS_WEB_PORT` ile değiştirilir).

- Veritabanında hiç kullanıcı yoksa `Bootstrap__*` değerleriyle Dekanlık rolünde bir yönetici oluşturulur. İlk girişte şifre değiştirmek zorunludur.
- İlk girişten sonra `Bootstrap__AdminUsername` ve `Bootstrap__AdminPassword` değerlerini `.env` dosyasından silin. Kullanıcı varken bu değerler yok sayılır. Sildikten sonra `docker compose up -d --wait` çalıştırın; aksi hâlde eski değerler çalışan API konteynerinin ortamında kalır.
- Kurulumda demo veri yoktur; yönetim panelinden akademik yıl, dönem, kullanıcı ve ders açılır.
- Boş, örnek ya da yer tutucu bir `Jwt__Key` ile API açılmaz.
- **Kurulumda HTTPS yoktur.** Arayüzü ağa açmadan önce önüne TLS sonlandıran bir ters vekil koyun.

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
| `admin@sds.local` | Dekanlık | `Seed__AdminPassword` |
| `admin.instructor@sds.local` | Dekanlık ve ders sorumlusu | `Seed__AdminInstructorPassword` |
| `department.head@sds.local` | Bölüm Başkanı | `Seed__AdminPassword` |
| `instructor@sds.local` | Ders sorumlusu | `Seed__InstructorPassword` |
| `assistant@sds.local` | Ders yardımcısı | `Seed__InstructorPassword` |

`Bologna__SnapshotPath` ile bir Bologna kopyası verilirse koordinatör hesapları da açılır. Geçici şifreleri `Credentials__PasswordFile` ile belirtilen, git dışında tutulması gereken dosyaya yazılır.

## Demo yığını ve sunum ekran turu

`scripts/demo-baslat.sh`, normal kurulumdan ayrı bir `sds-demo` yığını kurar (`http://127.0.0.1:8088`) ve herkese açık API üzerinden anonim demo verisi yükler: Bologna kataloğu, arşivlenmiş bir önceki dönem ve güncel dönemde tamamlanmış sınavlar. Parolalar ilk çalıştırmada üretilip git dışındaki `.demo/vars` dosyasına yazılır. `--sifirla` yalnız demo yığınının verisini silip yeniden kurar.

Betik, depoda bulunmayan `test-data/` altındaki yerel dosyaları ister: `bologna/bologna-bilgisayar-muhendisligi.json` ve `synthetic-exam-25/`.

```bash
scripts/demo-baslat.sh
cd frontend
npx playwright install chromium   # bir kez
npm run sunum-ekranlari           # video için: npm run sunum-ekranlari -- --video
```

Ekran görüntüleri ve indirilen raporlar git dışındaki `docs/sunum-ekranlari/` klasörüne yazılır.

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

Geri yükleme önce mevcut verinin `sds-geri-yukleme-oncesi-*.dump` yedeğini alır, işlem sırasında `api` ve `web` servislerini durdurur. Yedek volume aynı makinededir; kalıcı güvence için yerel kopyayı başka bir yere de saklayın. Zamanlanmış yedek yoktur. Yedekler kişisel veri içerir, erişimi sınırlayın.

### Migration öncesi otomatik yedek

Veritabanında uygulanmış migration varken bekleyen bir migration bulunursa API, uygulamadan önce `pg_dump` ile yedek alır. Yedek alınamazsa migration uygulanmaz ve açılış hata vererek durur. Boş veritabanında yedek alınmaz.

- Docker kurulumunda `pg_dump` API imajındadır ve yedekler yedek volume'una yazılır.
- Yerelde PostgreSQL 16 istemci araçları kurulu olmalıdır. `Backup__Directory` (varsayılan `backups/`) ve `Backup__PgDumpPath` ile ayarlanır.
- Parola komut satırına değil `PGPASSWORD` ortam değişkenine konur; `backups/` git'e girmez.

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
