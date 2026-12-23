// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace G29Ayar
{
    // Gerçek direksiyona hiçbir şey yazmaz.
    static class Tests
    {
        static int failed;

        static void Check(string name, bool ok)
        {
            Console.WriteLine((ok ? "OK    " : "HATA  ") + name);
            if (!ok) failed++;
        }

        static string Hex(WheelSettings s)
        {
            return string.Join(" | ", Protocol.Build(s).Select(b => BitConverter.ToString(b)));
        }

        [STAThread]
        static int Main(string[] args)
        {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            string dir = args[0];
            string file = Path.Combine(dir, "alt", "p.json");
            string legacy = Path.Combine(dir, "eski.json");
            foreach (string f in new[] { file, file + ".bak", legacy }) if (Directory.Exists(Path.GetDirectoryName(f))) File.Delete(f);
            Lang.Current = Lang.Turkish;

            foreach (var t in Lang.Texts)
                if (t.Value.Length != 2 || t.Value.Any(string.IsNullOrWhiteSpace) || t.Value[0].Contains("{0}") != t.Value[1].Contains("{0}"))
                    Check("çeviri eksik: " + t.Key, false);

            Check("900 derece, hepsi kapalı", Hex(new WheelSettings(900, 0, 0, 0)) ==
                "F8-81-84-03-00-00-00 | F5-00-00-00-00-00-00 | 43-00-00-00-00-00-00 | 83-00-00-00-00-00-00");
            Check("hepsi en yüksek", Hex(new WheelSettings(360, 100, 100, 100)) ==
                "F8-81-68-01-00-00-00 | FE-0D-07-07-FF-00-00 | 14-00-00-00-00-00-00 | 41-0C-0F-00-0F-00-FF | 81-0E-FF-FF-FF-00-00");
            Check("sınır dışı değerler kırpılır", Hex(new WheelSettings(5000, 900, -5, -1)) == Hex(new WheelSettings(900, 100, 0, 0)));
            int last = -1; bool rising = true;
            for (int i = 1; i <= 100; i++)
            {
                int force = Protocol.Build(new WheelSettings(900, i, 0, 0))[1][4];
                if (force < last || force == 0) rising = false;
                last = force;
            }
            Check("sertlik %1-%100 hep artar", rising);
            Check("uyumluluk modu tanıma", Protocol.IsG29Version(0x1350) && Protocol.IsG29Version(0x8901) && !Protocol.IsG29Version(0x1238));

            ProfileStore s = ProfileStore.Load(file);
            s.Profiles.Add(new Profile("Şahsi İğne ğüşöç", new WheelSettings(450, 61, 7, 3)));
            s.Selected = "Şahsi İğne ğüşöç";
            s.KeepApplied = true;
            s.Save(file); s.Save(file);
            ProfileStore r = ProfileStore.Load(file);
            Check("profil kaydedilip geri okunur", r.Profiles.Count == 6 && r.KeepApplied &&
                r.Find(r.Selected).Settings.SameAs(new WheelSettings(450, 61, 7, 3)));
            File.WriteAllText(file, "{bozuk");
            Check("bozuk dosya yedeklenir", ProfileStore.Load(file).Profiles.Count == 5 && File.Exists(file + ".bak"));
            File.Delete(file);

            string[] paths = Hid.ListPaths();
            int read = 0;
            foreach (string p in paths)
                try { using (var h = Hid.Open(p, false)) { Hid.GetCaps(h); Hid.GetVersion(h); read++; } }
                catch (System.ComponentModel.Win32Exception) { }
            Check("HID aygıtları listelenir (" + read + "/" + paths.Length + " okundu)", read > 0);

            var wheel = new Wheel();
            var view = new MainView(wheel, file, legacy);
            Window w = view.Window;
            w.ShowActivated = false;
            w.Show();
            Pump(400);
            Shot(w, Path.Combine(dir, "bagli-degil.png"));

            var spring = (Slider)w.FindName("SpringSlider");
            var save = (Button)w.FindName("SaveButton");
            Check("başta Kaydet kapalı", !save.IsEnabled);
            spring.Value = 73;
            Check("değişince Kaydet açılır", save.IsEnabled && ((TextBlock)w.FindName("SpringText")).Text == "%73");
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check("Kaydet diske yazar", !save.IsEnabled && ProfileStore.Load(file).Find("Varsayılan").Settings.Spring == 73);
            var box = (ComboBox)w.FindName("ProfileBox");
            box.SelectedIndex = 2;
            Check("profil değişince ayarlar gelir", ((Slider)w.FindName("RangeSlider")).Value == 360 &&
                ProfileStore.Load(file).Selected == "Formula");
            box.SelectedIndex = 0;
            Check("kayıtlı profile dönülür", spring.Value == 73);
            var second = new MainView(new Wheel(), file, legacy);
            Check("yeniden açılışta ayar korunur", ((Slider)second.Window.FindName("SpringSlider")).Value == 73);

            var lang = (ComboBox)w.FindName("LanguageBox");
            spring.Value = 50;
            lang.SelectedIndex = 1;
            Check("İngilizceye geçiş", ((TextBlock)w.FindName("SpringText")).Text == "50%" &&
                (string)save.Content == "Save" && box.SelectedItem.ToString() == "Default" && save.IsEnabled);
            ((Border)w.FindName("Banner")).Visibility = Visibility.Visible;
            Pump(300);
            Shot(w, Path.Combine(dir, "english.png"));
            ProfileStore saved = ProfileStore.Load(file);
            Check("dil kaydedilir, kaydırıcı kaydedilmez", saved.Language == "en" && saved.Selected == "Default" &&
                saved.Find("Default").Settings.Spring == 73);
            lang.SelectedIndex = 0;
            Check("Türkçeye dönüş", box.SelectedItem.ToString() == "Varsayılan" && (string)save.Content == "Kaydet");
            spring.Value = 73;
            w.Close();

            Lang.Current = Lang.English;
            string other = Path.Combine(dir, "alt", "q.json");
            File.Delete(other);
            var v2 = new MainView(new Wheel(), other, other);
            Window w2 = v2.Window;
            w2.ShowActivated = false;
            w2.Show();
            var box2 = (ComboBox)w2.FindName("ProfileBox");
            Check("silme sorusu İngilizce, vazgeçince silmez", Answer(w2, "DeleteButton", 1, Path.Combine(dir, "dialog.png")) == "Delete|Cancel" && box2.Items.Count == 5);
            Check("onaylanınca siler", Answer(w2, "DeleteButton", 0, null) == "Delete|Cancel" && box2.Items.Count == 4 && box2.SelectedItem.ToString() == "Racing");
            w2.Close();
            Lang.Current = Lang.Turkish;

            File.Move(file, legacy);
            Check("eski sürümün profilleri okunur", ProfileStore.Load(file, legacy).Find("Varsayılan").Settings.Spring == 73);

            UnplugRegression();
            Hardware();
            Console.WriteLine(failed == 0 ? "TÜMÜ GEÇTİ" : failed + " HATA");
            return failed;
        }

        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

        static object Field(object o, string name) { return o.GetType().GetField(name, Any).GetValue(o); }

        // Kablo çekilince okuyucu bağlantıyı kapatmış olur; bu durumda uygulama çöküyordu.
        static void UnplugRegression()
        {
            Type rt = typeof(Wheel).GetNestedType("Reader", BindingFlags.NonPublic);
            object r = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(rt);
            var h = new Microsoft.Win32.SafeHandles.SafeFileHandle(new IntPtr(1), false);
            h.Dispose();
            rt.GetField("h", Any).SetValue(r, h);
            rt.GetField("Failed", Any).SetValue(r, true);
            var w = new Wheel { ReadOnly = true };
            typeof(Wheel).GetField("reader", Any).SetValue(w, r);
            typeof(Wheel).GetField("handle", Any).SetValue(w, new Microsoft.Win32.SafeHandles.SafeFileHandle(new IntPtr(1), false));
            w.Start();
            Thread.Sleep(1200);
            Check("kablo çekilince ayakta kalır", ((Thread)Field(w, "worker")).IsAlive);
            w.Dispose();
        }

        // Düğmeye basar, açılan soruyu verilen sıradaki düğmeyle yanıtlar; düğme adlarını döner.
        static string Answer(Window w, string button, int choice, string shot)
        {
            string names = "";
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            t.Tick += delegate
            {
                t.Stop();
                Window d = w.OwnedWindows[0];
                var row = (StackPanel)((StackPanel)d.Content).Children[1];
                names = string.Join("|", row.Children.OfType<Button>().Select(b => b.Content));
                if (shot != null) Shot(d, shot);
                row.Children[choice].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            t.Start();
            ((Button)w.FindName(button)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            return names;
        }

        static void Hardware()
        {
            var w = new Wheel { ReadOnly = true };
            w.Start();
            Thread.Sleep(1500);
            if (w.Status != WheelStatus.Connected)
            {
                Console.WriteLine("ATLANDI direksiyon testi (" + w.Status + " " + w.ErrorText + ")");
                w.Dispose();
                return;
            }
            WheelInput i = w.Input;
            Check("bağlı G29: dokunmadan ilk konum okunur", i != null);
            if (i != null) Console.WriteLine("      konum {0:F3} gaz {1:F2} fren {2:F2} debriyaj {3:F2}", i.Steering, i.Throttle, i.Brake, i.Clutch);
            object old = Field(w, "reader");
            Hid.CancelIoEx((Microsoft.Win32.SafeHandles.SafeFileHandle)Field(old, "h"), IntPtr.Zero);
            Thread.Sleep(2500);
            Check("okuma kesilince yeniden bağlanır", w.Status == WheelStatus.Connected && w.Input != null && Field(w, "reader") != old);
            w.Dispose();
        }

        static void Pump(int ms)
        {
            var f = new DispatcherFrame();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
            t.Tick += delegate { t.Stop(); f.Continue = false; };
            t.Start();
            Dispatcher.PushFrame(f);
        }

        static void Shot(Window w, string file)
        {
            var root = (FrameworkElement)w.Content;
            int pw = (int)w.ActualWidth, ph = (int)(root.ActualHeight + root.Margin.Top + root.Margin.Bottom);
            var dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                dc.DrawRectangle(w.Background, null, new Rect(0, 0, pw, ph));
            }
            var bmp = new RenderTargetBitmap(pw, ph, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Render(root);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(file)) enc.Save(fs);
        }
    }
}
