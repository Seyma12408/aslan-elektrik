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
- `depo.` alt alan adını yerelde denemek için doğrudan `http://localhost:5080/depo` adresini kullanın.

> `_tema/` klasöründeki lisanslı Envato temasının asıl paketi repoya konmaz. Sitenin kullandığı dosyalar `wwwroot/tema` altındadır.

## aaPanel'e kurulum

### 1. Sunucu hazırlığı

1. **.NET 10 ASP.NET Core Runtime** kurun ([Microsoft talimatları](https://learn.microsoft.com/dotnet/core/install/linux)):
   ```bash
   sudo apt install -y aspnetcore-runtime-10.0     # veya dotnet-install.sh ile
   ```
2. aaPanel → **App Store** bölümünden **PostgreSQL Manager** ve **Nginx** kurun.
3. PostgreSQL'de veritabanını ve kullanıcısını oluşturun:
   ```sql
   CREATE USER aslan WITH PASSWORD 'guclu-bir-sifre';
   CREATE DATABASE aslan OWNER aslan;
   ```

### 2. Yayınlama

Kendi bilgisayarınızda:

```bash
cd AslanElektrik.Web
dotnet publish -c Release -o ../publish
```

`publish/` klasörünün içeriğini sunucuda `/www/wwwroot/aslanelektrik/app` klasörüne yükleyin. aaPanel → Files ile ya da `scp`/`rsync` ile yükleyebilirsiniz.

Yüklenen dosyalar ve belgeler kod klasöründen ayrı bir yerde durmalı. Böylece güncelleme sırasında silinmezler:

```bash
mkdir -p /www/wwwroot/aslanelektrik/data/uploads
chown -R www:www /www/wwwroot/aslanelektrik
```

### 3. Servis (systemd)

`/etc/systemd/system/aslanelektrik.service`:

```ini
[Unit]
Description=Aslaneroglu Elektrik
After=network.target postgresql.service

[Service]
WorkingDirectory=/www/wwwroot/aslanelektrik/app
ExecStart=/usr/bin/dotnet /www/wwwroot/aslanelektrik/app/AslanElektrik.Web.dll
Restart=always
RestartSec=5
User=www
Environment=ASPNETCORE_ENVIRONMENT=Production
Environment=ASPNETCORE_URLS=http://127.0.0.1:5080
Environment=ConnectionStrings__Default=Host=127.0.0.1;Database=aslan;Username=aslan;Password=guclu-bir-sifre
Environment=Seed__AdminPassword=IlkGiristeDegistirilecek!
Environment=Storage__UploadPath=/www/wwwroot/aslanelektrik/data/uploads

[Install]
WantedBy=multi-user.target
```

```bash
sudo systemctl daemon-reload
sudo systemctl enable --now aslanelektrik
sudo journalctl -u aslanelektrik -f        # loglar
```

Bu dosyada gizli bilgiler var, o yüzden izinlerini kısıtlayın: `chmod 600`.

aaPanel'deki **Supervisor** eklentisiyle de aynı komut ve ortam değişkenleri kullanılarak çalıştırılabilir.

### 4. Site ve Nginx

aaPanel → **Website → Add site** ile `aslanerogluelektrik.com`, `www.aslanerogluelektrik.com` ve `depo.aslanerogluelektrik.com` alan adlarını tek bir site olarak ekleyin. Ardından sitenin **Config** bölümünde `location /` bloğunu aşağıdakiyle değiştirin:

```nginx
client_max_body_size 60M;

location / {
    proxy_pass         http://127.0.0.1:5080;
    proxy_http_version 1.1;
    proxy_set_header   Host              $host;
    proxy_set_header   X-Forwarded-For   $proxy_add_x_forwarded_for;
    proxy_set_header   X-Forwarded-Proto $scheme;
    proxy_set_header   X-Forwarded-Host  $host;
    proxy_set_header   Upgrade           $http_upgrade;
    proxy_set_header   Connection        keep-alive;
}
```

- `Host` başlığı mutlaka iletilmelidir. Uygulama `depo.` ile başlayan istekleri depo uygulamasına yönlendirirken bu başlığa bakar.
- aaPanel'in eklediği statik dosya ve önbellek bloklarını (`location ~ .*\.(gif|jpg|js|css)$` vb.) silin. Aksi halde bu istekler uygulamaya ulaşmaz.

### 5. SSL

aaPanel → Site → **SSL → Let's Encrypt** bölümünde üç alan adını birlikte seçin ve **Force HTTPS** seçeneğini açın.

Telefon kamerasıyla barkod okuma **yalnızca HTTPS'te** çalışır.

### 6. İlk giriş

1. `https://aslanerogluelektrik.com/panel` adresine `admin` kullanıcısı ve `Seed__AdminPassword` şifresiyle girin.
2. **Profil** sayfasından şifreyi hemen değiştirin. Sonra servis dosyasındaki `Seed__AdminPassword` satırını silebilirsiniz.
3. **Ekip** sayfasından ofis ve teknisyen kullanıcılarını ekleyin.
4. **Stok → Konumlar** sayfasında depo ve araçları tanımlayın. Teknisyenlere araçlarını atayın.
5. **Site → Ayarlar** sayfasında telefon, adres, IBAN, vergi bilgisi, işçilik ücreti ve KDV oranını kontrol edin.

## Güncelleme

```bash
dotnet publish -c Release -o ../publish      # yerelde
# publish/ içeriğini sunucudaki app/ klasörüne yükleyin (data/ klasörüne dokunmayın)
sudo systemctl restart aslanelektrik
```

Yeni migration'lar açılışta kendiliğinden uygulanır.

## Yedekleme

İki şeyi düzenli yedekleyin:

- **Veritabanı**: aaPanel → Cron → *Backup Database* ile yapılabilir. Elle yedek almak için:
  ```bash
  pg_dump -U aslan -h 127.0.0.1 aslan | gzip > aslan-$(date +%F).sql.gz
  ```
- **Yüklenen dosyalar**: `/www/wwwroot/aslanelektrik/data/uploads`. İş fotoğrafları ve personel belgeleri `ozel/` alt klasöründedir. Bu dosyaları yalnızca giriş yapmış kullanıcılar görebilir.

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
