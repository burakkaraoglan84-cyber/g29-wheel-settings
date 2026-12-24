// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace G29Ayar
{
    public class Profile
    {
        public string Name { get; set; }
        public WheelSettings Settings { get; set; }

        public Profile() { }
        public Profile(string name, WheelSettings s) { Name = name; Settings = s; }
        public override string ToString() { return Name; }
    }

    public class ProfileStore
    {
        public List<Profile> Profiles { get; set; }
        public string Selected { get; set; }
        /// <summary>Açıksa uygulama kendi sertlik, direnç, sürtünme ve açı ayarını uygulamaz.</summary>
        public bool UseGameSettings { get; set; }
        public string Language { get; set; }
        /// <summary>Oyun verisinden üretilen kuvvetler, yüzde. Eski kayıtlarda yoksa varsayılan kalır.</summary>
        public int RoadFeel { get; set; }
        public int DriveFeel { get; set; }
        public int CornerWeight { get; set; }
        /// <summary>Oyun sürücüsünün kuvvet sınırı, yüzde.</summary>
        public int MaxForce { get; set; }

        public ProfileStore() { RoadFeel = 30; DriveFeel = 25; CornerWeight = 5; MaxForce = 50; }

        public static string DefaultPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "G29 Wheel Settings", "profiles.json");
            }
        }

        /// <summary>İlk sürümün ("G29 Ayar") kayıt yeri; profiller kaybolmasın diye okunur.</summary>
        public static string LegacyPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "G29 Ayar", "profiller.json");
            }
        }

        public static ProfileStore CreateDefault()
        {
            var s = new ProfileStore();
            s.Profiles = new List<Profile>
            {
                new Profile(Lang.DefaultProfile(0), new WheelSettings(900, 12, 0, 18) { Gap = 5 }),
                new Profile(Lang.DefaultProfile(1), new WheelSettings(540, 30, 15, 0)),
                new Profile(Lang.DefaultProfile(2), new WheelSettings(360, 40, 20, 0)),
                new Profile(Lang.DefaultProfile(3), new WheelSettings(900, 5, 0, 0)),
                new Profile(Lang.DefaultProfile(4), new WheelSettings(900, 35, 35, 15))
            };
            s.Selected = s.Profiles[0].Name;
            return s;
        }

        public Profile Find(string name)
        {
            return Profiles.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase));
        }

        /// <summary>Kullanıcının dokunmadığı hazır profil adlarını seçili dile çevirir.</summary>
        public void TranslateDefaultNames()
        {
            foreach (string[] names in Lang.ProfileNames)
            {
                string target = Lang.Current == Lang.Turkish ? names[0] : names[1];
                string source = Lang.Current == Lang.Turkish ? names[1] : names[0];
                Profile p = Find(source);
                if (p == null || Find(target) != null) continue;
                if (Selected == p.Name) Selected = target;
                p.Name = target;
            }
        }

        public static ProfileStore Load(string path, string legacyPath)
        {
            return Load(!File.Exists(path) && File.Exists(legacyPath) ? legacyPath : path);
        }

        public static ProfileStore Load(string path)
        {
            if (!File.Exists(path)) return CreateDefault();
            string json = File.ReadAllText(path);
            try
            {
                var s = new JavaScriptSerializer().Deserialize<ProfileStore>(json);
                if (s == null || s.Profiles == null) throw new InvalidDataException();
                s.Profiles.RemoveAll(p => p == null || string.IsNullOrWhiteSpace(p.Name) || p.Settings == null);
                if (s.Profiles.Count == 0) throw new InvalidDataException();
                foreach (Profile p in s.Profiles) p.Settings = p.Settings.Clamped();
                s.RoadFeel = Math.Max(0, Math.Min(100, s.RoadFeel));
                s.MaxForce = Math.Max(10, Math.Min(100, s.MaxForce));
                s.DriveFeel = Math.Max(0, Math.Min(100, s.DriveFeel));
                s.CornerWeight = Math.Max(0, Math.Min(100, s.CornerWeight));
                if (s.Find(s.Selected) == null) s.Selected = s.Profiles[0].Name;
                return s;
            }
            catch (Exception)
            {
                // Bozuk dosyayı silme, kenara koy.
                File.Copy(path, path + ".bak", true);
                return CreateDefault();
            }
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(this));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }
}
