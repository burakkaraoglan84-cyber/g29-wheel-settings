# G29 Wheel Settings

[English](README.md)

Logitech G29 direksiyonunu Windows ve Linux'ta ayarlamak için küçük bir uygulama. Türkçe ve İngilizce.

![G29 Wheel Settings](docs/screenshot-tr.png)

## Özellikler

- **Merkezleme sertliği, dönüş direnci, sürtünme ve dönüş açısı** (40° ile 900° arası); kaydırıcıyı oynattıkça uygulanır
- Düzenleyip ekleyebileceğin ve silebileceğin **profiller**; uygulama açılınca son kullandığın yüklenir
- Direksiyonu ortadayken serbest bırakan **orta boşluk** *(Windows)*
- Forza Horizon 6 için **oyun hissi**: toprak, tümsek, kenar tırtığı, çarpma, düz yol titreşimi ve viraj ağırlığı; G HUB gerekmez *(Windows)*
- Oyunların kendi kuvvetlerini G HUB olmadan direksiyona gönderen **oyun sürücüsü** (deneysel) ve kazalar için kuvvet sınırı *(Windows)*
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

## Oyunu hissetmek (Windows)

Uygulamanın üstündeki iki moddan birini seç. Oynarken uygulama açık kalsın.

### Kendi ayarlarım

Kendi sertlik, direnç, sürtünme ve açı ayarların geçerli olur. Uygulama, Forza Horizon 6'nın gönderdiği verilerden yol kuvvetlerini de üretir:

1. Oyunda **Settings › HUD and Gameplay** bölümünü aç.
2. **Data Out** ayarını On, **Data Out IP Address** ayarını `127.0.0.1`, **Data Out IP Port** ayarını `5607` yap.
3. Sürmeye başla. Uygulamada **Oyundan veri geliyor** yazar.

### Oyun ayarları (deneysel)

Kuvvetleri oyun verir, sen de oyunun kendi kuvvet geri bildirimi ayarlarından değiştirirsin.

1. Oyunu kapat, **Oyun ayarları**'nı seç ve **Oyun sürücüsünü kur** düğmesine bas. Yalnızca senin kullanıcına kurulur, yönetici izni istemez.
2. Oyunu aç. Direksiyon kazada fazla sertleşirse **Kuvvet sınırı**nı düşür.

Geri almak için oyunu kapatıp **Oyun sürücüsünü kaldır** düğmesine bas. Uygulamayı güncelledikten sonra bir kez aç, ardından oyunu yeniden başlat. Oyunlar sürücüyü yalnızca açılırken yükler.

> Oyun sürücüsü imzasızdır ve oyunun içine yüklenir. Hile koruma sistemlerinin buna nasıl davranacağı bilinmiyor, bu yüzden önce çevrimdışı dene. Forza Horizon 6 ile kullanıldı. Euro Truck Simulator 2 aynı arayüzü kullanıyor ama henüz denenmedi. Logitech'in kendi sürücüsü kuruluysa uygulama kuvvetleri ona bırakır.

## Bilmen gerekenler

- Linux'ta oyunların kuvvetlerini çekirdekteki sürücü sağlar ve bu uygulama onları değiştirmez. Orta boşluk, oyun hissi ve oyun sürücüsü Linux sürümünde yoktur.
- Yalnızca G29 desteklenir. G920 ve G923 farklı komutlar kullanır.
- Profiller Windows'ta `%APPDATA%\G29 Wheel Settings\profiles.json`, Linux'ta `~/.config/g29-wheel-settings/profiles.json` dosyasında saklanır. Biçimleri aynıdır.
- Uygulama internete bağlanmaz. Oyun verisini yalnızca kendi bilgisayarından alır.

## Derleme

**Windows:** SDK gerekmez. Betik, Windows ile gelen C# derleyicisini kullanır:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test
```

Uygulama `build\` klasörüne yazılır. Testleri atlamak için `-Test` yazma. Testler bağlı direksiyona hiçbir şey yazmaz.

Oyun sürücüsü `driver/` klasöründe derlenmiş olarak gelir. Kendin derlemek için [Zig](https://ziglang.org) 0.17.1 ile `sh driver/build.sh zig/yolu` çalıştır.

**Linux:** `sh linux/build.sh`, `.deb` ve `.tar.gz` dosyalarını `build/` klasöründe oluşturur. Testler için `cd linux && python3 test.py` çalıştır.

## Kaynaklar ve lisans

Direksiyon komutları Linux'un [hid-lg4ff](https://github.com/torvalds/linux/blob/master/drivers/hid/hid-lg4ff.c) sürücüsüne ve [new-lg4ff](https://github.com/berarma/new-lg4ff) projesine dayanır. Lisans: [GPL-2.0-or-later](LICENSE).

Bu resmî olmayan bir projedir; Logitech ile bağlantısı yoktur ve Logitech tarafından onaylanmamıştır. Logitech ve G29, sahiplerinin ticari markalarıdır. Kullanım sorumluluğu sana aittir.
