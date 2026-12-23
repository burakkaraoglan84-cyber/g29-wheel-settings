# G29 Wheel Settings

[English](README.md)

Logitech G29 direksiyonunu Windows ve Linux'ta ayarlamak için küçük bir uygulama. Türkçe ve İngilizce.

![G29 Wheel Settings](docs/screenshot-tr.png)

## Özellikler

- **Merkezleme sertliği, dönüş direnci, sürtünme ve dönüş açısı** (40° ile 900° arası); kaydırıcıyı oynattıkça uygulanır
- Düzenleyip ekleyebileceğin ve silebileceğin **profiller**; uygulama açılınca son kullandığın yüklenir
- Oyun ayarları değiştirirse 3 saniyede bir geri yükleyen **Oyun sırasında ayarları koru** seçeneği
- Direksiyon açısı ve pedallar için **canlı görünüm**

## Kurulum

Direksiyondaki anahtarı **PS3** konumuna getir, sonra USB kablosunu ve güç adaptörünü tak. Uygulamayı açmadan önce direksiyonun kendini kalibre etmesini bekle.

### Windows 10 ve 11

[Releases](../../releases/latest) sayfasından `G29.Wheel.Settings.exe` dosyasını indirip aç. Kurulum yok. Uygulama imzalı olmadığı için Windows ilk açılışta uyarı gösterebilir.

### Ubuntu, Linux Mint, Debian

[Releases](../../releases/latest) sayfasından `.deb` dosyasını indirip yazılım yükleyicinle aç ya da indirdiğin klasörde şunu çalıştır:

```sh
sudo apt install ./g29-wheel-settings_*_all.deb
```

### Fedora, Arch ve diğerleri

[Releases](../../releases/latest) sayfasından `linux.tar.gz` dosyasını indir, sonra şunları çalıştır:

```sh
tar xf g29-wheel-settings-*-linux.tar.gz
./g29-wheel-settings-*/install.sh
```

Yalnızca senin kullanıcına kurulur ve Python için GTK 3 eksikse bunu söyler. Direksiyonu ilk bağladığında uygulamadaki **İzin ver** düğmesine bas. Kaldırmak için `install.sh --uninstall` çalıştır.

> Linux sürümü Ubuntu, Fedora ve Arch üzerinde sanal bir direksiyonla test edildi, ama henüz gerçek bir G29 ile denenmedi. Denersen lütfen [sonucu bildir](../../issues).

![Linux sürümü](docs/screenshot-linux-tr.png)

## Bilmen gerekenler

- Oyunlardaki yol ve çarpışma kuvvetleri için Windows'ta G HUB ile kurulan Logitech sürücüsü gerekir. Linux'ta bunu çekirdekteki sürücü sağlar. Bu uygulama ikisinin de yerini tutmaz ve o kuvvetlerin gücünü değiştirmez. Bunun için oyunun kendi kuvvet geri bildirimi ayarını kullan.
- Yalnızca G29 desteklenir. G920 ve G923 farklı komutlar kullanır.
- Profiller Windows'ta `%APPDATA%\G29 Wheel Settings\profiles.json`, Linux'ta `~/.config/g29-wheel-settings/profiles.json` dosyasında saklanır. Biçimleri aynıdır.
- Uygulama internete bağlanmaz.

## Derleme

**Windows:** SDK gerekmez. Betik, Windows ile gelen C# derleyicisini kullanır:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test
```

Uygulama `build\` klasörüne yazılır. Testleri atlamak için `-Test` yazma. Testler bağlı direksiyona hiçbir şey yazmaz.

**Linux:** `sh linux/build.sh`, `.deb` ve `.tar.gz` dosyalarını `build/` klasöründe oluşturur. Testler için `cd linux && python3 test.py` çalıştır.

## Kaynaklar ve lisans

Direksiyon komutları Linux'un [hid-lg4ff](https://github.com/torvalds/linux/blob/master/drivers/hid/hid-lg4ff.c) sürücüsüne ve [new-lg4ff](https://github.com/berarma/new-lg4ff) projesine dayanır. Lisans: [GPL-2.0-or-later](LICENSE).

Bu resmî olmayan bir projedir; Logitech ile bağlantısı yoktur ve Logitech tarafından onaylanmamıştır. Logitech ve G29, sahiplerinin ticari markalarıdır. Kullanım sorumluluğu sana aittir.
