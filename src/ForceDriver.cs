// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.Win32;

namespace G29Ayar
{
    public enum DriverKind { None, Ours, Logitech }

    /// <summary>
    /// Oyunların kendi kuvvetlerini direksiyona ileten DirectInput sürücüsü (driver/g29ff.c).
    /// Yalnızca bu Windows kullanıcısına kaydedilir, yönetici izni gerekmez.
    /// </summary>
    public static class ForceDriver
    {
        // Windows'un G29 için aradığı sınıf; G HUB kuruluysa onun kaydı HKLM'dedir.
        const string Key = @"Software\Classes\CLSID\{1ED6DDBB-0401-4498-A093-7D249203200C}";
        const string ActiveEvent = @"Local\G29ForceDriver.Active";
        // Sürücü her değiştiğinde artır; driver/g29ff.c içindeki VERSION_EVENT ile aynı olmalı.
        const string CurrentEvent = @"Local\G29ForceDriver.v3";
        public const string OwnForcesEvent = @"Local\G29WheelSettings.OwnForces";

        /// <summary>Testler başka bir klasör kullanır.</summary>
        public static string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "G29 Wheel Settings");

        public static DriverKind Kind
        {
            get
            {
                if (Registered(RegistryHive.CurrentUser)) return DriverKind.Ours;
                return Registered(RegistryHive.LocalMachine) ? DriverKind.Logitech : DriverKind.None;
            }
        }

        /// <summary>Oyunun direksiyona uygulayabileceği en yüksek kuvvet, yüzde. Sürücü saniyede birkaç kez okur.</summary>
        public static void SetLimit(int percent) { Set("MaxForce", percent); }

        /// <summary>Orta boşluk, ortadan uca olan yolun binde biri olarak.</summary>
        public static void SetCenterGap(int permille) { Set("CenterGap", permille); }

        static void Set(string name, int value)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\G29 Wheel Settings"))
                k.SetValue(name, value, RegistryValueKind.DWord);
        }

        static RegistryView[] Views
        {
            get
            {
                return Environment.Is64BitOperatingSystem
                    ? new[] { RegistryView.Registry64, RegistryView.Registry32 } : new[] { RegistryView.Registry32 };
            }
        }

        static bool Registered(RegistryHive hive)
        {
            using (RegistryKey root = RegistryKey.OpenBaseKey(hive, Views[0]))
            using (RegistryKey k = root.OpenSubKey(Key + @"\InprocServer32"))
            {
                string file = k == null ? null : k.GetValue(null) as string;
                return !string.IsNullOrEmpty(file) && File.Exists(file.Trim('"'));
            }
        }

        public static void Install()
        {
            Directory.CreateDirectory(Folder);
            foreach (RegistryView view in Views)
            {
                string cpu = view == RegistryView.Registry64 ? "x64" : "x86";
                string file = Extract(cpu);
                using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, view))
                using (RegistryKey k = root.CreateSubKey(Key + @"\InprocServer32"))
                {
                    k.SetValue(null, file);
                    k.SetValue("ThreadingModel", "Both");
                }
            }
            RemoveFiles(true);
        }

        public static void Uninstall()
        {
            foreach (RegistryView view in Views)
                using (RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, view))
                    root.DeleteSubKeyTree(Key, false);
            RemoveFiles(false);
        }

        static byte[] Content(string cpu)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("g29ff-" + cpu + ".dll"))
            {
                var b = new byte[s.Length];
                for (int n = 0; n < b.Length;) n += s.Read(b, n, b.Length - n);
                return b;
            }
        }

        // Adında içeriğinin özeti var: oyun eski sürümü kullanırken yenisi yanına yazılabilir.
        static string FileFor(string cpu, byte[] content)
        {
            using (SHA256 sha = SHA256.Create())
                return Path.Combine(Folder, "g29ff-" + cpu + "-" + BitConverter.ToString(sha.ComputeHash(content), 0, 4).Replace("-", "") + ".dll");
        }

        static string Extract(string cpu)
        {
            byte[] content = Content(cpu);
            string file = FileFor(cpu, content);
            if (!File.Exists(file) || new FileInfo(file).Length != content.Length) File.WriteAllBytes(file, content);
            return file;
        }

        static void RemoveFiles(bool keepCurrent)
        {
            if (!Directory.Exists(Folder)) return;
            string x64 = FileFor("x64", Content("x64")), x86 = FileFor("x86", Content("x86"));
            foreach (string f in Directory.GetFiles(Folder, "g29ff-*.dll"))
            {
                if (keepCurrent && (f == x64 || f == x86)) continue;
                // Oyun açıkken silinemez; bir sonraki kurma ya da kaldırmada silinir.
                try { File.Delete(f); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        /// <summary>Uygulama yeni sürümse kurulu sürücüyü de yeniler.</summary>
        public static void Update()
        {
            if (Kind == DriverKind.Ours) Install();
        }

        /// <summary>Şu an bir oyun bu sürücüyle direksiyonu kullanıyor mu?</summary>
        public static bool Active { get { return Exists(ActiveEvent); } }

        /// <summary>Oyun, uygulama güncellenmeden önceki sürücüyle mi açık? Oyunlar sürücüyü yalnızca açılırken yükler.</summary>
        public static bool Outdated { get { return Active && !Exists(CurrentEvent); } }

        static bool Exists(string name)
        {
            EventWaitHandle h;
            if (!EventWaitHandle.TryOpenExisting(name, System.Security.AccessControl.EventWaitHandleRights.Synchronize, out h)) return false;
            h.Dispose();
            return true;
        }
    }
}
