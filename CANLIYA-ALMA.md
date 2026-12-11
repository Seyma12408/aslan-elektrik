# Canlıya alma rehberi (aaPanel + Cloudflare)

Bu rehber, Aslaneroğlu Elektrik sitesinin sunucuya ilk kez nasıl kurulduğunu ve sonra nasıl güncelleneceğini adım adım anlatır. Sıra önemlidir; adımları atlamadan, yazıldığı sırayla yapın.

> **Kural:** Sunucuda başka siteler de var (Nesiller, Kafgiyim, Kutvify vb.). Bu rehberdeki komutlar yalnızca `aslan` ile başlayan şeylere dokunur. Başka bir klasöre, veritabanına veya siteye **asla** dokunmayın.

Rehberde büyük harfle yazılmış yerler (`ROOT_SIFRESI`, `DB_SIFRESI`, `ADMIN_SIFRESI`) sizin dolduracağınız yerlerdir. Gerçek şifreleri bu dosyaya yazmayın.

---

## İçindekiler

- [A. Güncelleme (en sık yapacağınız iş)](#a-güncelleme)
- [B. Sıfırdan ilk kurulum](#b-sıfırdan-ilk-kurulum)
- [C. Sorun giderme](#c-sorun-giderme)

---

## A. Güncelleme

Kodda bir değişiklik yaptıktan sonra canlı siteyi güncellemek için yapılacaklar budur. Veritabanına ve yüklenen fotoğraflara dokunulmaz.

### A1. Bilgisayarda paketi hazırlayın

VS Code'da **Terminal → New Terminal** açın ve proje klasöründe şunu çalıştırın:

```powershell
cd AslanElektrik.Web
dotnet publish -c Release -r linux-x64 --self-contained true -o ..\publish
cd ..\publish
tar -a -c -f ..\aslanelektrik-sunucu.zip *
cd ..
```

Sonunda proje klasöründe `aslanelektrik-sunucu.zip` oluşur (yaklaşık 60 MB).

> `tar` komutunu kullanın, Windows'un "Sıkıştırılmış klasöre gönder" özelliğini **kullanmayın**: o, Linux'ta klasörleri bozuk açar.

### A2. Sunucuya yükleyin

1. aaPanel → **Files** → adres çubuğuna `/www/wwwroot/aslanelektrik/app` yazıp Enter'a basın.
2. **Upload** ile `aslanelektrik-sunucu.zip` dosyasını yükleyin.
3. Zip'e sağ tıklayın → **Unzip** → hedef `/www/wwwroot/aslanelektrik/app` → **Confirm**. Aynı adlı dosyaların üzerine yazılacağını söyler; bu istenen şeydir.
4. Zip dosyasını silin.

> `data` klasörüne **dokunmayın**: iş fotoğrafları ve belgeler oradadır.

### A3. Uygulamayı yeniden başlatın

aaPanel → **Terminal**:

```bash
chmod +x /www/wwwroot/aslanelektrik/app/AslanElektrik.Web
chown -R www:www /www/wwwroot/aslanelektrik
systemctl restart aslanelektrik; sleep 15; curl -s -o /dev/null -w "%{http_code}\n" http://127.0.0.1:5080/
```

Sonuç **`200`** olmalı. Veritabanında değişiklik gerekiyorsa uygulama açılırken kendisi yapar.

Son olarak tarayıcıda siteyi açıp **Ctrl+F5** ile kontrol edin. Cloudflare eski dosyaları gösteriyorsa: Cloudflare → **Caching → Configuration → Purge Everything**.

---

## B. Sıfırdan ilk kurulum

Bu bölüm, site sunucuda hiç yokken yapılacakları anlatır. Sonuçta üç adres çalışır:

| Adres | Ne açılır |
|---|---|
| `https://aslanerogluelektrik.com` | Tanıtım sitesi |
| `https://aslanerogluelektrik.com/panel` | Yönetim paneli |
| `https://depo.aslanerogluelektrik.com` | Depo / saha uygulaması |

Yapı şöyledir:

```
Ziyaretçi → Cloudflare → nginx (aaPanel sitesi) → .NET uygulaması (127.0.0.1:5080) → PostgreSQL (aslan)
```

### B0. Gerekenler

- aaPanel'e giriş bilgileri
- Sunucu IP'si (şu an `159.195.227.224`)
- aaPanel'de PostgreSQL kurulu olmalı (**App Store → Installed** listesinde görünür)
- Cloudflare hesabına erişim
- Bilgisayarda .NET 10 SDK (paketi hazırlamak için)

### B1. Paketi hazırlayın

[A1](#a1-bilgisayarda-paketi-hazırlayın) adımının aynısı.

### B2. Sunucuyu kontrol edin

aaPanel → **Terminal** (bu komut hiçbir şeyi değiştirmez):

```bash
uname -m; ss -ltnp | grep -E ':5080\b' || echo "PORT 5080 BOS"
```

- İlk satırda **`x86_64`** yazmalı. `aarch64` yazarsa A1'deki `linux-x64` yerine `linux-arm64` kullanın.
- Son satırda **`PORT 5080 BOS`** yazmalı. Yazmıyorsa o portu başka bir uygulama kullanıyordur: aşağıdaki tüm `5080` geçen yerleri boş bir portla değiştirin (örn. `5081`).

### B3. Veritabanını oluşturun

> **Önemli:** aaPanel'in **Add DB** ekranıyla oluşturulan kullanıcının şifresi bizde PostgreSQL'e doğru yazılmadı ve uygulama bağlanamadı. Bu yüzden veritabanını doğrudan Terminal'den oluşturun.

1. PostgreSQL yönetici şifresini öğrenin: aaPanel → **Databases → PgSQL → Root password**. Kutudaki şifreyi **kopyalayın** ve **Cancel**'a basın. **Confirm'e basmayın**, yoksa şifre değişir.
2. Uygulama için yeni bir şifre üretin (Terminal'de):
   ```bash
   openssl rand -base64 24 | tr -d '/+=' | cut -c1-20
   ```
   Çıkan şifreyi not edin; aşağıda `DB_SIFRESI` yerine bu yazılacak.
3. Terminal'e yapıştırın (iki yeri doldurarak, tek tırnakları silmeden):
   ```bash
   export PGPASSWORD='ROOT_SIFRESI'
   psql -h 127.0.0.1 -U postgres -d postgres -c "CREATE USER aslan WITH PASSWORD 'DB_SIFRESI';"
   psql -h 127.0.0.1 -U postgres -d postgres -c "CREATE DATABASE aslan OWNER aslan;"
   unset PGPASSWORD
   ```
   `CREATE ROLE` ve `CREATE DATABASE` yazmalı.
4. Bağlantıyı test edin:
   ```bash
   PGPASSWORD='DB_SIFRESI' psql -h 127.0.0.1 -U aslan -d aslan -c "select 'BAGLANTI TAMAM';"
   ```
   **`BAGLANTI TAMAM`** yazmalı. Yazmıyorsa sonraki adıma geçmeyin.
5. (İsteğe bağlı) Veritabanının aaPanel listesinde görünmesi için: **Databases → PgSQL → Get DB from server**.

Tabloları siz oluşturmayın; uygulama ilk açılışta kendisi kurar.

### B4. Dosyaları yükleyin

1. aaPanel → **Files** → adres çubuğuna `/www/wwwroot` yazıp Enter. Adres çubuğunda **Root dir > www > wwwroot** görünmeli.
   > `/opt` veya başka bir sitenin klasöründe (örn. `Nesiller-Portal-Yonetim`) **olmadığınızdan** emin olun.
2. **New → New Directory** → `aslanelektrik`. İçine girin.
3. İçinde iki klasör açın: `app` ve `data`.
4. `app` içine girin → **Upload** → `aslanelektrik-sunucu.zip`.
5. Zip'e sağ tıklayın → **Unzip** → hedef `/www/wwwroot/aslanelektrik/app`, şifre boş → **Confirm**.
6. Listede `wwwroot` klasörü ve `AslanElektrik.Web` dosyası görünmeli. Zip'i silin.

### B5. Uygulamayı servis olarak başlatın

1. Panel için bir admin şifresi belirleyin (ya da B3'teki `openssl` komutuyla üretin). Bu, `ADMIN_SIFRESI` olacak.
2. Terminal'e yapıştırın (`DB_SIFRESI` ve `ADMIN_SIFRESI` yerlerini doldurarak):

```bash
mkdir -p /www/wwwroot/aslanelektrik/data/uploads
chmod +x /www/wwwroot/aslanelektrik/app/AslanElektrik.Web
chown -R www:www /www/wwwroot/aslanelektrik

cat > /etc/systemd/system/aslanelektrik.service <<'EOF'
[Unit]
Description=Aslaneroglu Elektrik
After=network.target

[Service]
WorkingDirectory=/www/wwwroot/aslanelektrik/app
ExecStart=/www/wwwroot/aslanelektrik/app/AslanElektrik.Web
Restart=always
RestartSec=5
User=www
Environment=ASPNETCORE_ENVIRONMENT=Production
Environment=ASPNETCORE_URLS=http://127.0.0.1:5080
Environment=ConnectionStrings__Default=Host=127.0.0.1;Database=aslan;Username=aslan;Password=DB_SIFRESI
Environment=Seed__AdminPassword=ADMIN_SIFRESI
Environment=Storage__UploadPath=/www/wwwroot/aslanelektrik/data/uploads

[Install]
WantedBy=multi-user.target
EOF

chmod 600 /etc/systemd/system/aslanelektrik.service
systemctl daemon-reload
systemctl enable --now aslanelektrik
sleep 15; curl -s -o /dev/null -w "%{http_code}\n" http://127.0.0.1:5080/
```

Sonuç **`200`** olmalı. Değilse: [C. Sorun giderme](#c-sorun-giderme).

> `curl -sI ...` ile kontrol ederseniz `405 Method Not Allowed` görebilirsiniz; bu da uygulamanın çalıştığını gösterir, sorun değildir.

### B6. aaPanel'de siteyi ekleyin

1. aaPanel → **Website** → **PHP project** sekmesi → **Add site**.
   - **Domain** (her biri ayrı satırda):
     ```
     aslanerogluelektrik.com
     www.aslanerogluelektrik.com
     depo.aslanerogluelektrik.com
     ```
   - **FTP:** Not create · **Database:** Not create · **PHP version:** **Static**
   - **Confirm**.

   > Sitede PHP çalışmaz; "PHP project" yalnızca aaPanel'in site kaydının adıdır.

2. Sitenin **Conf** → **Config** sekmesini açın. En alttaki son `}` işaretinin **hemen üstüne** şunu yapıştırıp **Save**'e basın:

```nginx
    # --- Aslaneroglu Elektrik uygulamasi ---
    client_max_body_size 60M;

    location ^~ /.well-known/acme-challenge/ {
        root /www/wwwroot/aslanerogluelektrik.com;
    }

    location ^~ / {
        proxy_pass http://127.0.0.1:5080;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $http_cf_connecting_ip;
        proxy_set_header X-Forwarded-Proto https;
        proxy_set_header X-Forwarded-Host $host;
        proxy_read_timeout 120s;
    }
```

- `root` satırındaki yol, site eklenirken aaPanel'in verdiği **Website path** ile aynı olmalı.
- `X-Forwarded-For $http_cf_connecting_ip` satırı Cloudflare **turuncu bulut** (Proxied) içindir. Cloudflare kullanılmayacaksa (gri bulut) bu satırı `proxy_set_header X-Forwarded-For $remote_addr;` yapın; yoksa site herkesi tek kişi sanar ve iletişim formu herkese kapanır.

### B7. Cloudflare DNS (gri bulut)

Cloudflare → alan adı → **DNS → Records** → her biri için **Add record**:

| Type | Name | IPv4 address | Proxy status |
|---|---|---|---|
| A | `@` | sunucu IP | **DNS only** (gri) |
| A | `www` | sunucu IP | **DNS only** (gri) |
| A | `depo` | sunucu IP | **DNS only** (gri) |

> Cloudflare yeni kayıtları turuncu getirir: her kayıtta bulutu **gri** yapmayı unutmayın. SSL alınana kadar gri kalmalı.
> Var olan MX (e-posta) kayıtlarına dokunmayın.

Birkaç dakika sonra `http://aslanerogluelektrik.com` açılmalı.

### B8. SSL sertifikası

1. aaPanel → **Website** → site → **Conf** → **SSL** → **Let's Encrypt**.
2. Doğrulama yöntemi: **File verification**. Üç alan adını da işaretleyin → **Apply**.
3. **Current Certs – [Deployed]** yazmalı. aaPanel sertifikayı süresi dolmadan kendisi yeniler.

> Bu ekranın görüntüsünü kimseyle paylaşmayın: **Private key** kutusu gizli kalmalıdır.

### B9. Cloudflare'i açın (turuncu bulut)

1. **SSL/TLS → Overview**: modun **Full** veya **Full (strict)** olduğundan emin olun. **Flexible** seçmeyin (sonsuz yönlendirme olur).
2. **DNS → Records**: üç kaydı da **Edit** → Proxy status **turuncu (Proxied)** → **Save**.
3. (İsteğe bağlı) **SSL/TLS → Edge Certificates → Always Use HTTPS**: açık. `http://` ile gelenleri `https://`'e yönlendirir.

### B10. Kontrol ve ilk giriş

1. `https://aslanerogluelektrik.com`: site açılmalı.
2. `https://depo.aslanerogluelektrik.com`: depo giriş sayfası açılmalı.
3. `https://aslanerogluelektrik.com/panel`: `admin` + `ADMIN_SIFRESI` ile girin.
4. Sağ üstteki isim → **Profil** → şifreyi değiştirin.
5. **Ekip & Yetkiler**: ofis ve teknisyen kullanıcılarını ekleyin.
6. **Stok & Malzeme → Konumlar**: depo ve araçları tanımlayın.
7. **Web Sitesi → Ayarlar**: telefon, adres, IBAN, KDV oranı vb. bilgileri kontrol edin.

---

## C. Sorun giderme

Önce uygulamanın kayıtlarına bakın (hiçbir şeyi değiştirmez):

```bash
systemctl status aslanelektrik --no-pager | head -5
journalctl -u aslanelektrik --since "5 min ago" --no-pager | grep -E "MessageText|Exception:|Now listening" | tail -10
```

| Görülen | Sebep | Çözüm |
|---|---|---|
| `password authentication failed for user "aslan"` | Veritabanı şifresi PostgreSQL'dekiyle uyuşmuyor | B3'teki yönetici şifresiyle düzeltin: `psql -h 127.0.0.1 -U postgres -d postgres -c "ALTER USER aslan WITH PASSWORD 'DB_SIFRESI';"` (önce `export PGPASSWORD='ROOT_SIFRESI'`), sonra `systemctl restart aslanelektrik` |
| `password authentication failed for user "postgres"` | Yönetici şifresi yanlış | aaPanel → PgSQL → Root password'den doğru şifreyi kopyalayın (Cancel ile kapatın) |
| `/www/server/pgsql/bin/psql: Permission denied` | aaPanel'in psql'i bu kullanıcıyla çalışmıyor | `su postgres ...` yerine B3'teki `psql -h 127.0.0.1 -U postgres` yöntemini kullanın |
| `curl` hiçbir şey yazmıyor | Uygulama açılamadı | Yukarıdaki `journalctl` komutuyla sebebine bakın |
| `Now listening on: http://127.0.0.1:5080` görünüyor ama site açılmıyor | nginx ayarı eksik | B6'daki Config bloğunu kontrol edin |
| `502 Bad Gateway` | Uygulama durmuş | `systemctl restart aslanelektrik` |
| `Too many redirects` | Cloudflare SSL modu **Flexible** | Cloudflare → SSL/TLS → **Full** yapın |
| Let's Encrypt hata veriyor | Bulut turuncu ya da `acme-challenge` yolu yanlış | DNS kayıtlarını gri yapın; B6'daki `root` yolunu Website path ile karşılaştırın |
| Telefonda barkod kamerası açılmıyor | Sayfa `http://` ile açılmış | `https://` ile açın |
| Değişiklikler sitede görünmüyor | Tarayıcı / Cloudflare önbelleği | Ctrl+F5; Cloudflare → Caching → Purge Everything |

## Yedekleme

- **Veritabanı:** aaPanel → **Databases → PgSQL** → `aslan` satırında **Backup**. Otomatik yedek için aaPanel → **Cron** → *Backup Database*.
- **Dosyalar:** `/www/wwwroot/aslanelektrik/data/uploads` klasörü (aaPanel → Files → sağ tık → Compress → indir).

Yedekleri düzenli olarak sunucunun dışına da (bilgisayar, Google Drive vb.) indirin.
