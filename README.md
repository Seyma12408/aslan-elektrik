# Aslaneroğlu Elektrik

Bu depoda Aslaneroğlu Elektrik için üç uygulama var. Hepsi tek bir ASP.NET Core MVC (.NET 10) projesinde çalışır ve PostgreSQL kullanır.

| Bölüm | Adres | Ne işe yarar |
|---|---|---|
| Tanıtım sitesi | `aslanerogluelektrik.com` | Hizmetler, projeler, yorumlar ve iletişim/teklif formu. Açılışta yıldırım animasyonu oynar. |
| Yönetim paneli (VoltPanel) | `aslanerogluelektrik.com/panel` | İşler, takvim, talepler, müşteriler, teklifler, stok, uyum/ölçümler, raporlar, site içeriği, ekip ve saha haritası |
| Saha & Depo | `depo.aslanerogluelektrik.com` | Teknisyen mobil uygulaması: barkod ile giriş, çıkış ve sayım, günün işleri, kontrol listesi, fotoğraf, ölçüm ve imza |

Üç rol vardır:

- **Yönetici**: her şeye erişir.
- **Ofis**: ekip ve site ayarları dışındaki her şeye erişir.
- **Teknisyen**: yalnızca depo/saha uygulamasını kullanır.

## Geliştirme ortamı

Gerekenler: .NET 10 SDK ve PostgreSQL 15 veya üstü.

```bash
cd AslanElektrik.Web
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Database=aslan;Username=aslan;Password=..."
dotnet user-secrets set "Seed:AdminPassword" "GucluBirSifre!"
dotnet run --launch-profile http        # http://localhost:5080
```

- Veritabanı tabloları ilk açılışta migration'larla kendiliğinden oluşur.
- `admin` kullanıcısı da ilk açılışta oluşturulur.
- İlk açılışta bir kez **örnek veriler** eklenir: müşteri, iş emri, teklif, talep, ölçüm, ürün ve stok hareketleri. Adlarında “(örnek)” yazar. Panelin üstündeki uyarıdan ya da *Web Sitesi → Ayarlar* sayfasından tek tuşla kaldırılır; bir kez kaldırılınca tekrar eklenmez. Hiç eklenmesin isterseniz `Seed:DemoData=false` ayarını verin.
- `depo.` alt alan adını yerelde denemek için doğrudan `http://localhost:5080/depo` adresini kullanın.

> `_tema/` klasöründeki lisanslı Envato temasının asıl paketi repoya konmaz. Sitenin kullandığı dosyalar `wwwroot/tema` altındadır.

## Canlıya alma ve güncelleme

Sunucuya kurulum, güncelleme, Cloudflare ayarları, yedekleme ve sorun giderme adım adım **[CANLIYA-ALMA.html](CANLIYA-ALMA.html)** dosyasında (tarayıcıda açın) görsel olarak anlatılıyor. Kısa özeti [CANLIYA-ALMA.md](CANLIYA-ALMA.md) dosyasında.

Kısaca:

- Uygulama .NET'i içinde taşıyan bir Linux paketi olarak yayınlanır, sunucuya .NET kurmak gerekmez.
- Sunucuda `systemd` servisi olarak `127.0.0.1:5080` üzerinde çalışır.
- aaPanel'deki nginx sitesi istekleri bu servise iletir.
- Cloudflare proxy üzerinden yayınlanır.

## Proje yapısı

```
AslanElektrik.Web/
  Controllers/        tanıtım sitesi ve özel dosya sunumu
  Areas/Panel/        VoltPanel yönetim paneli
  Areas/Depo/         Saha & Depo mobil uygulaması (barkod)
  Services/           iş kuralları (iş, stok, dosya, ayarlar, numaralandırma)
  Data/               EF Core DbContext, migration'lar, başlangıç verisi
  wwwroot/            tema, css/js, kütüphaneler
```
