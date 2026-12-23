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
            { "Keep", new[] { "Oyun sırasında ayarları koru", "Keep settings while gaming" } },
            { "KeepHint", new[] { "Oyun ayarları değiştirirse 3 saniyede bir geri yükler. Uygulama açık kalmalı.", "Restores your settings every 3 seconds if a game changes them. Keep this app open." } },
            { "Banner", new[] { "Logitech G HUB açık ve bu ayarları değiştirebilir. Ayarlarının kalması için aşağıdaki “Oyun sırasında ayarları koru” seçeneğini aç.", "Logitech G HUB is running and may change these settings. To keep yours, turn on “Keep settings while gaming” below." } },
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
