// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;

namespace G29Ayar
{
    /// <summary>Arayüz metinleri / UI strings. Sıra / order: Türkçe, English.</summary>
    public static class Lang
    {
        public const string Turkish = "tr", English = "en";

        /// <summary>Hazır profil adları; dil değişince değiştirilmemiş adlar da çevrilir.</summary>
        public static readonly string[][] ProfileNames =
        {
            new[] { "Varsayılan", "Default" },
            new[] { "Yarış", "Racing" },
            new[] { "Formula", "Formula" },
            new[] { "Drift", "Drift" },
            new[] { "Kamyon", "Truck" }
        };

        public static readonly Dictionary<string, string[]> Texts = new Dictionary<string, string[]>
        {
            { "Language", new[] { "Dil", "Language" } },
            { "Profile", new[] { "Profil", "Profile" } },
            { "Save", new[] { "Kaydet", "Save" } },
            { "SaveAs", new[] { "Farklı kaydet", "Save as" } },
            { "Delete", new[] { "Sil", "Delete" } },
            { "Cancel", new[] { "Vazgeç", "Cancel" } },
            { "DontSave", new[] { "Kaydetme", "Don't save" } },
            { "Overwrite", new[] { "Üzerine yaz", "Overwrite" } },
            { "Close", new[] { "Kapat", "Close" } },
            { "Throttle", new[] { "Gaz", "Throttle" } },
            { "Brake", new[] { "Fren", "Brake" } },
            { "Clutch", new[] { "Debriyaj", "Clutch" } },
            { "Spring", new[] { "Merkezleme sertliği", "Centering stiffness" } },
            { "SpringHint", new[] { "Direksiyonu ortaya geri çeken yay. Yükseldikçe çevirmek zorlaşır.", "The spring that pulls the wheel back to center. Higher is harder to turn." } },
            { "Damper", new[] { "Dönüş direnci", "Damping" } },
            { "DamperHint", new[] { "Hızlı çevirdikçe artan ağırlık. Titremeyi ve savrulmayı azaltır.", "Weight that grows the faster you turn. Reduces shaking and overshoot." } },
            { "Friction", new[] { "Sürtünme", "Friction" } },
            { "FrictionHint", new[] { "Her hızda hissedilen sabit ağırlık. Hidroliksiz direksiyon hissi verir.", "Constant weight at any speed. Feels like steering without power assist." } },
            { "Range", new[] { "Dönüş açısı", "Rotation range" } },
            { "RangeHint", new[] { "Direksiyonun bir uçtan diğerine toplam dönüşü.", "Total rotation from one end to the other." } },
            { "Mode", new[] { "Ayar kaynağı", "Settings source" } },
            { "ModeMine", new[] { "Kendi ayarlarım", "My settings" } },
            { "ModeGame", new[] { "Oyun ayarları", "Game settings" } },
            { "ModeMineHint", new[] { "Aşağıdaki ayarlar geçerli. Oyun değiştirirse açı ve sertlik 3 saniyede bir geri yüklenir.", "The settings below apply. If a game changes rotation or centering, they are restored every 3 seconds." } },
            { "ModeGameHint", new[] { "Sertlik, direnç ve sürtünme kapalı, dönüş açısı geçerli. Oyun içindeki kuvvet ayarlarının çalışması için oyun sürücüsünü kur.", "Centering, damping and friction are off. Rotation range still applies. Install the game driver to make the force settings inside your games work." } },
            { "ModeGameDriverHint", new[] { "Sertlik, direnç ve sürtünme kapalı, dönüş açısı geçerli. Kuvvetleri oyun verir, gücünü oyunun içinden ayarla. Sürücüyü yeni kurduysan oyunu yeniden başlat.", "Centering, damping and friction are off. Rotation range still applies. The game provides the forces. Adjust them in the game. Restart the game if you just installed the driver." } },
            { "RestartGame", new[] { "Oyun hâlâ eski sürücüyü kullanıyor. Kuvvet sınırının ve düzeltmelerin çalışması için oyunu kapatıp yeniden aç.", "The game is still using the old driver. Close and reopen the game for the force limit and fixes to work." } },
            { "Gap", new[] { "Orta boşluk", "Center gap" } },
            { "GapHint", new[] { "Direksiyon ortadayken serbest kalır, bu açıdan sonra çekiş başlar. Yol titreşimi kesilmez.", "The wheel is loose at center and starts pulling past this angle. Road vibration still comes through." } },
            { "MaxForce", new[] { "Kuvvet sınırı", "Force limit" } },
            { "MaxForceHint", new[] { "Kazada direksiyonun kaskatı olmasını önler. Düşürdükçe çarpmalar yumuşar.", "Keeps the wheel from locking up in a crash. Lower means softer impacts." } },
            { "InstallDriver", new[] { "Oyun sürücüsünü kur", "Install game driver" } },
            { "RemoveDriver", new[] { "Oyun sürücüsünü kaldır", "Remove game driver" } },
            { "DriverFailed", new[] { "Oyun sürücüsü değiştirilemedi:\n\n{0}", "The game driver could not be changed:\n\n{0}" } },
            { "Banner", new[] { "Logitech G HUB açık ve bu ayarları değiştirebilir. Uygulama açık kaldıkça açı ve sertlik 3 saniyede bir geri yüklenir.", "Logitech G HUB is running and may change these settings. While this app is open, rotation and centering are restored every 3 seconds." } },
            { "Game", new[] { "Oyun hissi", "Game feel" } },
            { "GameSetup", new[] { "Forza Horizon 6’da Settings › HUD and Gameplay bölümünde Data Out: On, IP Address: 127.0.0.1, IP Port: {0} yap. Logitech sürücüsü gerekmez, bu uygulama açık kalmalı.", "In Forza Horizon 6, go to Settings › HUD and Gameplay and set Data Out: On, IP Address: 127.0.0.1, IP Port: {0}. No Logitech driver needed. Keep this app open." } },
            { "GameWaiting", new[] { "Oyundan veri bekleniyor", "Waiting for game data" } },
            { "GameReceiving", new[] { "Oyundan veri geliyor", "Receiving game data" } },
            { "GamePortBusy", new[] { "{0} numaralı portu başka bir program kullanıyor", "Another program is using port {0}" } },
            { "GameNative", new[] { "Kuvvetleri oyun veriyor", "The game provides the forces" } },
            { "DriveFeel", new[] { "Düz yol titreşimi", "Cruising vibration" } },
            { "DriveFeelHint", new[] { "Giderken sürekli titreme, hızla artar.", "Constant vibration that grows with speed." } },
            { "RoadFeel", new[] { "Bozuk yol ve darbe", "Rough road and impacts" } },
            { "RoadFeelHint", new[] { "Toprak, tümsek, kenar tırtığı ve çarpma.", "Dirt, bumps, rumble strips and impacts." } },
            { "CornerWeight", new[] { "Viraj ağırlığı", "Cornering weight" } },
            { "CornerWeightHint", new[] { "Hızla ağırlaşır, ön lastikler kayınca hafifler.", "Heavier with speed, lighter in slides." } },
            { "TestFeel", new[] { "Titreşimi dene", "Test vibration" } },
            { "Off", new[] { "Kapalı", "Off" } },
            { "Percent", new[] { "%{0}", "{0}%" } },
            { "Connected", new[] { "G29 bağlı", "G29 connected" } },
            { "ConnectedHint", new[] { "Değişiklikler anında uygulanır.", "Changes apply instantly." } },
            { "Switching", new[] { "G29 hazırlanıyor", "Preparing G29" } },
            { "SwitchingHint", new[] { "Direksiyon kendi moduna geçiyor.", "The wheel is switching to its native mode." } },
            { "Ps4", new[] { "G29 PS4 modunda", "G29 is in PS4 mode" } },
            { "Ps4Hint", new[] { "Direksiyondaki anahtarı PS3 konumuna getirip USB'yi yeniden tak.", "Set the switch on the wheel to PS3 and reconnect the USB cable." } },
            { "Error", new[] { "Direksiyonla iletişim kurulamadı", "Can't communicate with the wheel" } },
            { "Disconnected", new[] { "Direksiyon bağlı değil", "Wheel not connected" } },
            { "DisconnectedHint", new[] { "USB kablosunu ve güç adaptörünü tak.", "Plug in the USB cable and the power adapter." } },
            { "AskSave", new[] { "“{0}” profilindeki değişiklikler kaydedilsin mi?", "Save the changes to the “{0}” profile?" } },
            { "AskOverwrite", new[] { "“{0}” zaten var. Üzerine yazılsın mı?", "“{0}” already exists. Overwrite it?" } },
            { "AskDelete", new[] { "“{0}” profili silinsin mi?", "Delete the “{0}” profile?" } },
            { "NewName", new[] { "Yeni profilin adı", "Name of the new profile" } },
            { "SaveFailed", new[] { "Ayarlar kaydedilemedi:\n\n{0}", "Settings could not be saved:\n\n{0}" } },
            { "Crash", new[] { "Uygulama beklenmedik şekilde durdu:\n\n{0}", "The app stopped unexpectedly:\n\n{0}" } }
        };

        static int index = SystemDefault == Turkish ? 0 : 1;

        public static string SystemDefault
        {
            get { return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == Turkish ? Turkish : English; }
        }

        public static string Current
        {
            get { return index == 0 ? Turkish : English; }
            set { index = value == Turkish ? 0 : 1; }
        }

        public static string T(string key, params object[] args)
        {
            string s = Texts[key][index];
            return args.Length == 0 ? s : string.Format(s, args);
        }

        public static string DefaultProfile(int i) { return ProfileNames[i][index]; }
    }
}
