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
            Watchdog(Thread.CurrentThread, 25);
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
            WheelSettings on = new WheelSettings(900, 30, 20, 10);
            Check("yinelemede efekt yuvalarına dokunulmaz", Protocol.Build(on, on).All(b => b[0] == 0xf8 || b[0] == 0xfe || b[0] == 0x14));
            Check("yalnız değişen yuva gönderilir", Protocol.Build(new WheelSettings(900, 30, 0, 10), on).Select(b => b[0]).SequenceEqual(new byte[] { 0xf8, 0xfe, 0x14, 0x43 }));
            WheelSettings loose = new WheelSettings(900, 20, 0, 0) { Gap = 9 };
            Check("orta boşluk yaya iki yandan işlenir", Hex(loose).Contains("F5-00-00-00-00-00-00 | 21-0B-7D-82-11-") && Protocol.Build(loose).All(b => b[0] != 0xfe));
            Check("boşluk kapanınca eski yay geri gelir", Protocol.Build(new WheelSettings(900, 20, 0, 0), loose).Select(b => b[0]).SequenceEqual(new byte[] { 0xf8, 0x23, 0xfe, 0x14 }));
            Check("sertlik 0 iken boşluk yayı da durur", Protocol.Spring(0, 0.02).Select(b => b[0]).SequenceEqual(new byte[] { 0xf5, 0x23 }));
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
            s.UseGameSettings = true; s.DriveFeel = 77; s.MaxForce = 35;
            s.Save(file); s.Save(file);
            ProfileStore r = ProfileStore.Load(file);
            Check("profil kaydedilip geri okunur", r.Profiles.Count == 6 && r.UseGameSettings && r.DriveFeel == 77 && r.RoadFeel == 30 && r.MaxForce == 35 &&
                r.Find(r.Selected).Settings.SameAs(new WheelSettings(450, 61, 7, 3)));
            File.WriteAllText(file, "{bozuk");
            var fresh = ProfileStore.CreateDefault();
            Check("varsayılan ayarlar", fresh.Find(fresh.Selected).Settings.SameAs(new WheelSettings(900, 12, 0, 18) { Gap = 5 }) &&
                fresh.RoadFeel == 30 && fresh.DriveFeel == 25 && fresh.CornerWeight == 5 && !fresh.UseGameSettings);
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
            var mode = (RadioButton)w.FindName("ModeGame");
            var mine = (StackPanel)w.FindName("MinePanel");
            Func<WheelSettings> applied = () => (WheelSettings)Field(wheel, "desired");
            mode.IsChecked = true;
            ((Slider)w.FindName("RangeSlider")).Value = 540;
            ((Slider)w.FindName("GapSlider")).Value = 6;
            Pump(200);
            ((StackPanel)w.FindName("LimitPanel")).Visibility = Visibility.Visible;
            Pump(100);
            Shot(w, Path.Combine(dir, "oyun-modu.png"));
            var scroller = (ScrollViewer)w.FindName("Scroller");
            double full = w.MaxHeight;
            w.MaxHeight = 500; Pump(300);
            Shot(w, Path.Combine(dir, "kisa.png"));
            Check("kısa ekranda yalnız dikey çubuk çıkar", scroller.ComputedVerticalScrollBarVisibility == Visibility.Visible &&
                scroller.ComputedHorizontalScrollBarVisibility != Visibility.Visible && scroller.ViewportWidth >= 24 + 846);
            w.MaxHeight = full; Pump(100);
            Check("oyun ayarlarında kendi ayarlar bırakılır", !mine.IsEnabled && applied().SameAs(new WheelSettings(540, 0, 0, 0) { Gap = 6 }) &&
                !(bool)Field(wheel, "keep") && ProfileStore.Load(file).UseGameSettings);
            Check("sürücü varsa oyun hissi susar, yoksa sürer", wheel.Game.Suspended == (ForceDriver.Kind == DriverKind.Logitech));
            ((Slider)w.FindName("RangeSlider")).Value = 900;
            ((Slider)w.FindName("GapSlider")).Value = 5;
            ((RadioButton)w.FindName("ModeMine")).IsChecked = true;
            Check("kendi ayarlarım geri gelir", mine.IsEnabled && applied().Spring == 50 && (bool)Field(wheel, "keep") &&
                !wheel.Game.Suspended && !ProfileStore.Load(file).UseGameSettings);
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

            GameFeelTests();
            UnplugRegression();
            Hardware();
            Console.WriteLine(failed == 0 ? "TÜMÜ GEÇTİ" : failed + " HATA");
            return failed;
        }

        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

        static object Field(object o, string name) { return o.GetType().GetField(name, Any).GetValue(o); }

        static byte[] Packet(uint ms, float speed, float surface, float leftSuspension, int driving = 1)
        {
            var b = new byte[Telemetry.PacketSize];
            Action<int, float> f = (o, v) => BitConverter.GetBytes(v).CopyTo(b, o);
            BitConverter.GetBytes(driving).CopyTo(b, 0);
            BitConverter.GetBytes(ms).CopyTo(b, 4);
            f(68, leftSuspension); f(72, 0.5f); f(76, 0.5f); f(80, 0.5f);
            f(148, surface); f(152, surface);
            f(256, speed);
            return b;
        }

        // Sabit veriyle titreşimin en yüksek değerini ölçer.
        static double Peak(Telemetry t)
        {
            var s = new FeelSynth();
            double max = 0;
            for (int i = 0; i < 500; i++) { s.Step(t, 0.004); max = Math.Max(max, Math.Abs(s.Vibration)); }
            return max;
        }

        static void GameFeelTests()
        {
            Telemetry dirt = Telemetry.Parse(Packet(0, 20, 0.5f, 0.5f)), road = Telemetry.Parse(Packet(0, 20, 0.01f, 0.5f));
            Check("paket okunur, yanlış boy atılır", dirt.Driving && dirt.Speed == 20 && dirt.Surface[1] == 0.5 &&
                dirt.Suspension[3] == 0.5 && Telemetry.Parse(new byte[311]) == null);
            Check("bozuk sayı kuvvet üretmez", Peak(Telemetry.Parse(Packet(0, float.NaN, float.PositiveInfinity, 0.5f))) == 0);
            Check("toprak asfalttan güçlü (" + Peak(dirt).ToString("F2") + " / " + Peak(road).ToString("F2") + ")", Peak(dirt) > 3 * Peak(road) && Peak(dirt) < 1);
            Check("dururken titremez", Peak(Telemetry.Parse(Packet(0, 0, 1, 0.5f))) == 0);

            var s = new FeelSynth();
            Telemetry flat = Telemetry.Parse(Packet(1000, 20, 0, 0.5f)), bump = Telemetry.Parse(Packet(1016, 20, 0, 0.65f));
            for (int i = 0; i < 100; i++) s.Step(flat, 0.004);
            double before = Math.Abs(s.Vibration);
            s.Step(bump, 0.004);
            double kick = Math.Abs(s.Vibration);
            for (int i = 0; i < 100; i++) s.Step(bump, 0.004);
            Check("tümsek vurur ve söner (" + kick.ToString("F2") + ")", before < 0.01 && kick > 0.3 && Math.Abs(s.Vibration) < 0.01);

            Func<float, double> cruising = v => {
                var x = new FeelSynth(); double max = 0;
                Telemetry even = Telemetry.Parse(Packet(0, v, 0, 0.5f));
                for (int i = 0; i < 1000; i++) { x.Step(even, 0.004); max = Math.Max(max, Math.Abs(x.Cruise)); }
                return max;
            };
            Check("düz yol titreşimi hızla artar (" + cruising(8).ToString("F2") + " / " + cruising(35).ToString("F2") + ")",
                cruising(0) == 0 && cruising(8) > 0.05 && cruising(35) > 1.5 * cruising(8) && cruising(35) <= 0.5);

            Telemetry slow = Telemetry.Parse(Packet(0, 3, 0, 0.5f)), fast = Telemetry.Parse(Packet(0, 40, 0, 0.5f)), slide = Telemetry.Parse(Packet(0, 40, 0, 0.5f));
            slide.Slip[0] = 2.5;
            Func<Telemetry, double> weigh = t => { var x = new FeelSynth(); for (int i = 0; i < 300; i++) x.Step(t, 0.004); return x.Weight; };
            Check("ağırlık hızla artar, kayınca azalır", weigh(fast) > 2 * weigh(slow) && weigh(slide) < 0.5 * weigh(fast));

            int port = 0;
            using (var probe = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0)))
                port = ((System.Net.IPEndPoint)probe.Client.LocalEndPoint).Port;
            var game = new GameFeel(port) { RoadFeel = 50, CornerWeight = 50 };
            var sent = new System.Collections.Generic.List<byte[]>();
            var w = new Wheel(game) { Sink = sent.Add };
            w.Apply(new WheelSettings(900, 10, 0, 0));
            MethodInfo step = typeof(Wheel).GetMethod("GameStep", Any);
            Action tick = () => step.Invoke(w, new object[] { game.Current });
            tick();
            Check("oyun yokken komut gitmez", sent.Count == 0 && game.State == GameState.Waiting);
            game.Start();
            Thread.Sleep(200);
            using (var u = new System.Net.Sockets.UdpClient())
            {
                for (uint i = 0; i < 60; i++)
                {
                    byte[] p = Packet(i * 16, 30, 0.5f, 0.5f);
                    u.Send(p, p.Length, "127.0.0.1", port);
                    for (int k = 0; k < 4; k++) { Thread.Sleep(4); tick(); }
                }
                byte[][] force = sent.Where(c => c[0] == 0x11).ToArray();
                Check("oyun verisi direksiyon titreşimine dönüşür (" + force.Length + " komut)", game.State == GameState.Receiving && force.Length > 20 &&
                    force.Any(c => c[2] > 0x88) && force.Any(c => c[2] < 0x78) && force.All(c => c[1] == 8 && c[3] == 0x80 && Math.Abs(c[2] - 0x80) <= 50));
                Check("viraj ağırlığı merkezlemeyi artırır", sent.Any(c => c[0] == 0xfe));
                Check("oyun hissi yalnız kendi komutlarını kullanır", sent.All(c => new byte[] { 0x11, 0xfe, 0x14 }.Contains(c[0])));
                sent.Clear();
                byte[] paused = Packet(2000, 30, 0.5f, 0.5f, 0);
                u.Send(paused, paused.Length, "127.0.0.1", port);
                Thread.Sleep(60);
                tick();
                Check("duraklatınca kuvvet durur, yay geri gelir", sent.Count == 3 && sent[0][0] == 0x13 && sent[1][0] == 0xfe && sent[2][0] == 0x14);
                byte[] again = Packet(3000, 30, 0.5f, 0.5f);
                u.Send(again, again.Length, "127.0.0.1", port);
                Thread.Sleep(60);
                tick(); sent.Clear();
                Thread.Sleep(350);
                tick();
                Check("veri kesilince kuvvet durur", sent.Count > 0 && sent[0][0] == 0x13);
            }
            sent.Clear();
            w.GameHasControl = true;
            w.Apply(new WheelSettings(540, 50, 50, 50));
            typeof(Wheel).GetMethod("SendIfNeeded", Any).Invoke(w, null);
            Check("kontrol oyundayken yalnız açı gönderilir", sent.Count == 1 && BitConverter.ToString(sent[0]) == "F8-81-1C-02-00-00-00");

            var second = new GameFeel(port);
            second.Start();
            Thread.Sleep(200);
            Check("dolu port bildirilir", second.State == GameState.PortBusy);
            second.Dispose();
            game.Dispose();

            sent.Clear();
            var t2 = new Wheel(new GameFeel(port)) { Sink = sent.Add };
            t2.Game.Test();
            for (int i = 0; i < 50; i++) { Thread.Sleep(4); step.Invoke(t2, new object[] { t2.Game.Current }); }
            Check("deneme düğmesi oyunsuz titretir", sent.Any(c => c[0] == 0x11) && sent.All(c => Math.Abs(c[2] - 0x80) <= 20));
        }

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

        /// <summary>Test takılırsa nerede beklediğini yazar ve kapatır.</summary>
        static void Watchdog(Thread main, int seconds)
        {
            var t = new Thread(delegate()
            {
                Thread.Sleep(seconds * 1000);
#pragma warning disable 618
                main.Suspend();
                var stack = new System.Diagnostics.StackTrace(main, false);
                main.Resume();
#pragma warning restore 618
                Console.WriteLine("HATA  test takıldı:\n" + stack);
                Environment.Exit(2);
            }) { IsBackground = true };
            t.Start();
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
