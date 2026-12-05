# Mimari yaklaşım

SDS, frontend tarafında özellik bazlı modüler yapı, backend tarafında Clean Architecture katmanları kullanır.

## Backend katmanları

- `SDS.Domain`: Framework bağımsız varlıklar ve enum'lar; hiçbir projeye bağımlı değildir.
- `SDS.Application`: DTO'lar, servis arayüzleri ve saf hesaplayıcılar; yalnız Domain'e bağımlıdır.
- `SDS.Infrastructure`: EF Core ve PostgreSQL, migration'lar, dosya ayrıştırıcıları, servis uygulamaları, rapor üretimi, yedekleme ve başlangıç verisi.
- `SDS.Api`: HTTP endpoint'leri, middleware, kimlik bilgisi ve dependency injection composition root.
- `SDS.Tests`: Servis ve hesaplama davranışlarını doğrulayan xUnit testleri (SQLite bellek içi / EF InMemory).

## Bağımlılık yönü

`Application → Domain`, `Infrastructure → Application + Domain`, `Api → Application + Infrastructure` (Infrastructure yalnız kayıt ve açılış için). Controller yalnız servisi çağırır ve ortak yanıt zarfını döner; iş kuralı taşımaz.

## Yetki

Rol ve kapsam `RoleAssignment` (Dekanlık, Bölüm Başkanlığı) ve `CourseStaff` (dersin sorumlusu, yardımcısı) kayıtlarından gelir. Servisler erişimi ortak erişim politikasından denetler; kritik işlemler denetim kaydına yazılır.

## Frontend

`app` rota ve uygulama girişini, `components` ortak arayüzü, `features` iş alanlarını, `services` API çağrılarını, `hooks` sorgu yönetimini, `types` ortak modelleri ve `styles` görsel temeli taşır.

## Çalışma düzeni

Docker kurulumunda `web` (Nginx) derlenmiş arayüzü sunar ve `/api` isteklerini `api` konteynerine iletir; yalnız web portu yayımlanır. `api` açılışta bekleyen migration varsa önce `pg_dump` ile yedek alır, sonra uygular. Veritabanı ve yedekler ayrı kalıcı volume'lardadır.
