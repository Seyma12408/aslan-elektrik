# Canlıya alma

👉 **Görsel rehber:** [CANLIYA-ALMA.html](CANLIYA-ALMA.html) dosyasını tarayıcıda açın. İçinde kopyala düğmeleri, şifre kutuları ve işaretlenebilir adımlar var.

> Sunucuda başka siteler de var. Sadece adında `aslan` geçen şeylere dokunun.

## 🔄 Güncelleme: 3 adım

| # | Nerede | Ne yapılacak |
|---|---|---|
| 1 | 💻 Bilgisayar | `dotnet publish` ile paketi hazırlayın, `tar` ile zip yapın |
| 2 | 🖥️ aaPanel → Files | Zip'i `/www/wwwroot/aslanelektrik/app` klasörüne yükleyip açın. **`data` klasörüne dokunmayın.** |
| 3 | 🖥️ aaPanel → Terminal | `systemctl restart aslanelektrik` → `200` görmelisiniz |

## 🚀 İlk kurulum: 10 adım

| # | Nerede | Ne yapılacak |
|---|---|---|
| 1 | 💻 Bilgisayar | Paketi hazırlayın |
| 2 | 🖥️ Terminal | Port 5080 boş mu, kontrol edin |
| 3 | 🖥️ Terminal | `aslan` veritabanını oluşturun (aaPanel'in Add DB'si **değil**) |
| 4 | 🖥️ Files | `/www/wwwroot/aslanelektrik/app` klasörüne yükleyin |
| 5 | 🖥️ Terminal | Servisi kurup başlatın → `200` |
| 6 | 🖥️ Website | Siteyi ekleyin (PHP: **Static**) ve Config satırlarını yapıştırın |
| 7 | ☁️ Cloudflare | 3 A kaydı ekleyin, bulut **gri** |
| 8 | 🖥️ Website → SSL | Let's Encrypt, 3 alan adı |
| 9 | ☁️ Cloudflare | Mod **Full**, bulut **turuncu** |
| 10 | 🌐 Tarayıcı | Kontrol edin, `/panel`'e girip şifreyi değiştirin |

Komutların tamamı ve sorun çözme rehberi görsel sayfada.
