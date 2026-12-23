# G29 Wheel Settings

[English](README.md)

Logitech G29 direksiyonunu ayarlamak için küçük bir Windows uygulaması. Tek `.exe`, kurulum yok, Türkçe ve İngilizce.

![G29 Wheel Settings](docs/screenshot-tr.png)

## Özellikler

- **Merkezleme sertliği, dönüş direnci, sürtünme ve dönüş açısı** (40° ile 900° arası); kaydırıcıyı oynattıkça uygulanır
- Düzenleyip ekleyebileceğin ve silebileceğin **profiller**; uygulama açılınca son kullandığın yüklenir
- Oyun ayarları değiştirirse 3 saniyede bir geri yükleyen **Oyun sırasında ayarları koru** seçeneği
- Direksiyon açısı ve pedallar için **canlı görünüm**

## Kurulum

1. [Releases](../../releases/latest) sayfasından `G29.Wheel.Settings.exe` dosyasını indir.
2. Direksiyondaki anahtarı **PS3** konumuna getir, sonra USB kablosunu ve güç adaptörünü tak.
3. Direksiyon kendini kalibre etmeyi bitirince uygulamayı aç.

Windows 10 veya 11 gerekir. Uygulama imzalı olmadığı için Windows ilk açılışta uyarı gösterebilir.

## Bilmen gerekenler

- Oyunlardaki yol ve çarpışma kuvvetleri için G HUB ile kurulan Logitech sürücüsü gerekir. Bu uygulama onun yerini tutmaz ve o kuvvetlerin gücünü değiştirmez. Bunun için oyunun kendi kuvvet geri bildirimi ayarını kullan.
- Yalnızca G29 desteklenir. G920 ve G923 farklı komutlar kullanır.
- Profiller `%APPDATA%\G29 Wheel Settings\profiles.json` dosyasında saklanır.
- Uygulama internete bağlanmaz.

## Derleme

SDK gerekmez. Betik, Windows ile gelen C# derleyicisini kullanır:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test
```

Uygulama `build\` klasörüne yazılır. Testleri atlamak için `-Test` yazma. Testler bağlı direksiyona hiçbir şey yazmaz.

## Kaynaklar ve lisans

Direksiyon komutları Linux'un [hid-lg4ff](https://github.com/torvalds/linux/blob/master/drivers/hid/hid-lg4ff.c) sürücüsüne ve [new-lg4ff](https://github.com/berarma/new-lg4ff) projesine dayanır. Lisans: [GPL-2.0-or-later](LICENSE).

Bu resmî olmayan bir projedir; Logitech ile bağlantısı yoktur ve Logitech tarafından onaylanmamıştır. Logitech ve G29, sahiplerinin ticari markalarıdır. Kullanım sorumluluğu sana aittir.
