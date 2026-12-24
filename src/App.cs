// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

[assembly: AssemblyTitle("G29 Wheel Settings")]
[assembly: AssemblyProduct("G29 Wheel Settings")]
[assembly: AssemblyDescription("Settings app for the Logitech G29 racing wheel")]
[assembly: AssemblyVersion("1.2.0.0")]
// Olmazsa .NET eski sürüm uyumluluk davranışıyla çalışır (ör. ekran ölçekleme).
[assembly: TargetFramework(".NETFramework,Version=v4.6.2", FrameworkDisplayName = ".NET Framework 4.6.2")]

namespace G29Ayar
{
    public static class Program
    {
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);

        [STAThread]
        public static void Main()
        {
            bool first;
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, "G29WheelSettings.Show", out first))
            {
                if (!first)
                {
                    // Zaten açık: öne gelmesini iste ve çık.
                    AllowSetForegroundWindow(-1);
                    show.Set();
                    return;
                }
                try { Run(show); }
                catch (Exception ex)
                {
                    MessageBox.Show(Lang.T("Crash", ex.Message), MainView.Title, MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        static void Run(EventWaitHandle show)
        {
            using (var wheel = new Wheel())
            {
                var view = new MainView(wheel, ProfileStore.DefaultPath, ProfileStore.LegacyPath);
                PowerModeChangedEventHandler onPower = (s, e) => { if (e.Mode == PowerModes.Resume) wheel.Resend(); };
                SystemEvents.PowerModeChanged += onPower;
                RegisteredWaitHandle wait = ThreadPool.RegisterWaitForSingleObject(show,
                    delegate { view.Window.Dispatcher.BeginInvoke(new Action(view.BringToFront)); }, null, -1, false);
                try
                {
                    try { ForceDriver.Update(); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    wheel.Start();
                    new Application().Run(view.Window);
                }
                finally
                {
                    wait.Unregister(null);
                    SystemEvents.PowerModeChanged -= onPower;
                }
            }
        }
    }

    public class MainView
    {
        public const string Title = "G29 Wheel Settings";

        public readonly Window Window;
        readonly Wheel wheel;
        readonly string path;
        readonly ProfileStore store;
        Profile current;
        bool loading;
        int tick;

        readonly Slider road, weight;
        readonly TextBlock roadText, weightText, gameText, gameSetup;
        readonly Ellipse gameDot;
        readonly Button testButton;
        readonly DispatcherTimer saveTimer;
        readonly Slider spring, damper, friction, range;
        readonly TextBlock springText, damperText, frictionText, rangeText, statusText, statusHint, angleText;
        readonly ComboBox profileBox, languageBox;
        readonly Button saveButton, deleteButton;
        readonly RadioButton modeMine, modeGame;
        readonly TextBlock modeHint, driveText;
        readonly StackPanel minePanel;
        readonly Slider drive;
        readonly Button driverButton;
        readonly StackPanel limitPanel;
        readonly Slider limit, gap;
        readonly TextBlock gapText;
        readonly TextBlock limitText;
        readonly Ellipse statusDot;
        readonly Border banner;
        readonly TextBlock bannerText;
        readonly StackPanel livePanel;
        readonly RotateTransform rotation;
        readonly ProgressBar throttle, brake, clutch;

        public MainView(Wheel wheel, string path, string legacyPath)
        {
            this.wheel = wheel;
            this.path = path;
            store = ProfileStore.Load(path, legacyPath);
            if (store.Language != null) Lang.Current = store.Language;

            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream("MainWindow.xaml"))
                Window = (Window)XamlReader.Load(s);
            using (Stream s = asm.GetManifestResourceStream("app.ico"))
                Window.Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);

            spring = Get<Slider>("SpringSlider"); springText = Get<TextBlock>("SpringText");
            damper = Get<Slider>("DamperSlider"); damperText = Get<TextBlock>("DamperText");
            friction = Get<Slider>("FrictionSlider"); frictionText = Get<TextBlock>("FrictionText");
            range = Get<Slider>("RangeSlider"); rangeText = Get<TextBlock>("RangeText");
            statusText = Get<TextBlock>("StatusText"); statusHint = Get<TextBlock>("StatusHint");
            statusDot = Get<Ellipse>("StatusDot"); angleText = Get<TextBlock>("AngleText");
            profileBox = Get<ComboBox>("ProfileBox"); languageBox = Get<ComboBox>("LanguageBox");
            saveButton = Get<Button>("SaveButton"); deleteButton = Get<Button>("DeleteButton");
            modeMine = Get<RadioButton>("ModeMine"); modeGame = Get<RadioButton>("ModeGame");
            modeHint = Get<TextBlock>("ModeHint"); minePanel = Get<StackPanel>("MinePanel");
            limitPanel = Get<StackPanel>("LimitPanel"); limit = Get<Slider>("LimitSlider"); limitText = Get<TextBlock>("LimitText");
            gap = Get<Slider>("GapSlider"); gapText = Get<TextBlock>("GapText");
            driverButton = Get<Button>("DriverButton");
            driverButton.Click += delegate { ToggleDriver(); };
            drive = Get<Slider>("DriveSlider"); driveText = Get<TextBlock>("DriveText"); banner = Get<Border>("Banner"); bannerText = Get<TextBlock>("BannerText");
            livePanel = Get<StackPanel>("LivePanel"); rotation = Get<RotateTransform>("WheelRotation");
            throttle = Get<ProgressBar>("Throttle"); brake = Get<ProgressBar>("Brake"); clutch = Get<ProgressBar>("Clutch");

            road = Get<Slider>("RoadSlider"); roadText = Get<TextBlock>("RoadText");
            weight = Get<Slider>("WeightSlider"); weightText = Get<TextBlock>("WeightText");
            gameText = Get<TextBlock>("GameText"); gameSetup = Get<TextBlock>("GameSetup");
            gameDot = Get<Ellipse>("GameDot"); testButton = Get<Button>("TestButton");

            ApplyTexts();
            languageBox.ItemsSource = new[] { "Türkçe", "English" };
            languageBox.SelectedIndex = Lang.Current == Lang.Turkish ? 0 : 1;
            languageBox.SelectionChanged += delegate
            {
                ChangeLanguage(languageBox.SelectedIndex == 0 ? Lang.Turkish : Lang.English);
            };

            // Küçük ekranlarda ve yüksek ölçeklemede pencere taşmasın; gerekirse içeriği kayar.
            Window.MaxHeight = SystemParameters.WorkArea.Height;
            Window.MaxWidth = SystemParameters.WorkArea.Width;
            // Pencere ekrana sığmayınca dikey çubuğa yer aç, yoksa gereksiz bir yatay çubuk da çıkar.
            var scroller = Get<ScrollViewer>("Scroller");
            double width = Window.Width;
            scroller.ScrollChanged += delegate
            {
                Window.Width = width + (scroller.ComputedVerticalScrollBarVisibility == Visibility.Visible ? SystemParameters.VerticalScrollBarWidth : 0);
            };

            foreach (Slider s in new[] { spring, damper, friction, range, gap })
                s.ValueChanged += delegate { if (!loading) SettingsChanged(); };
            foreach (Button b in Get<StackPanel>("RangePresets").Children.OfType<Button>())
            {
                double degrees = double.Parse((string)b.Tag);
                b.Click += delegate { range.Value = degrees; };
            }
            profileBox.SelectionChanged += delegate { if (!loading) ProfilePicked(); };
            saveButton.Click += delegate { SaveCurrent(); };
            Get<Button>("NewButton").Click += delegate { SaveAs(); };
            deleteButton.Click += delegate { DeleteCurrent(); };

            (store.UseGameSettings ? modeGame : modeMine).IsChecked = true;
            modeGame.Checked += delegate { ModePicked(true); };
            modeMine.Checked += delegate { ModePicked(false); };
            Window.Closing += OnClosing;

            // Oyun hissi profile bağlı değil; kaydırıcı durunca kendiliğinden kaydedilir.
            saveTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(600), DispatcherPriority.Normal,
                delegate { saveTimer.Stop(); Persist(); }, Window.Dispatcher);
            saveTimer.Stop();
            // Aşağıdaki değerler tek tek konurken sürücüye yarım ayar gitmesin diye olaylar sonra bağlanır.
            road.Value = store.RoadFeel;
            drive.Value = store.DriveFeel;
            weight.Value = store.CornerWeight;
            limit.Value = store.MaxForce;
            ShowGameValues();
            foreach (Slider s in new[] { road, drive, weight, limit })
                s.ValueChanged += delegate { ShowGameValues(); saveTimer.Stop(); saveTimer.Start(); };
            testButton.Click += delegate { wheel.Game.Test(); wheel.Wake(); };

            Show(store.Find(store.Selected));

            var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Render,
                delegate { Refresh(); }, Window.Dispatcher);
            timer.Start();
            Refresh();
        }

        T Get<T>(string name) where T : class
        {
            var x = Window.FindName(name) as T;
            if (x == null) throw new InvalidOperationException("Arayüz öğesi yok: " + name);
            return x;
        }

        void ApplyTexts()
        {
            foreach (string key in Lang.Texts.Keys) Window.Resources["T." + key] = Lang.T(key);
        }

        void ChangeLanguage(string language)
        {
            if (language == Lang.Current) return;
            Lang.Current = language;
            store.Language = language;
            store.TranslateDefaultNames();
            ApplyTexts();
            ListProfiles();
            ShowValues();
            ShowGameValues();
            ShowMode();
            ShowBanner();
            RefreshStatus();
            Persist();
        }

        public void BringToFront()
        {
            if (Window.WindowState == WindowState.Minimized) Window.WindowState = WindowState.Normal;
            Window.Activate();
        }

        void ListProfiles()
        {
            bool before = loading;
            loading = true;
            profileBox.ItemsSource = null;
            profileBox.ItemsSource = store.Profiles.ToList();
            profileBox.SelectedItem = current;
            loading = before;
        }

        WheelSettings OnScreen()
        {
            return new WheelSettings((int)Math.Round(range.Value), (int)Math.Round(spring.Value),
                (int)Math.Round(damper.Value), (int)Math.Round(friction.Value)) { Gap = (int)Math.Round(gap.Value) };
        }

        bool Unsaved { get { return !OnScreen().SameAs(current.Settings); } }

        void Show(Profile p)
        {
            loading = true;
            current = p;
            store.Selected = p.Name;
            ListProfiles();
            spring.Value = p.Settings.Spring;
            damper.Value = p.Settings.Damper;
            friction.Value = p.Settings.Friction;
            range.Value = p.Settings.Range;
            gap.Value = p.Settings.Gap;
            loading = false;
            SettingsChanged();
        }

        void SettingsChanged()
        {
            ShowValues();
            ApplyMode();
        }

        void ModePicked(bool game)
        {
            store.UseGameSettings = game;
            ApplyMode();
            Persist();
        }

        /// <summary>Oyun ayarlarında direksiyon bir kez boşa alınır, sonra oyuna bırakılır.</summary>
        void ApplyMode()
        {
            bool game = store.UseGameSettings;
            // Önce ayar, sonra devir: boşa alma komutu denetim hâlâ bizdeyken gider.
            wheel.Apply(game ? new WheelSettings(OnScreen().Range, 0, 0, 0) { Gap = OnScreen().Gap } : OnScreen());
            wheel.SetKeep(!game);
            minePanel.IsEnabled = !game;
            // Oyun ayarlarında etkisi olmayan kaydırıcıları gösterme.
            minePanel.Visibility = game ? Visibility.Collapsed : Visibility.Visible;
            ConfigureDriver();
            ShowMode();
        }

        void ShowMode()
        {
            DriverKind kind = ForceDriver.Kind;
            bool game = store.UseGameSettings;
            // Oyun sürücüyü gerçekten kullanana kadar uygulamanın ürettiği his sürer.
            wheel.Game.Suspended = game && (wheel.GameHasControl || kind == DriverKind.Logitech);
            modeHint.Text = Lang.T(!game ? "ModeMineHint" : kind == DriverKind.None ? "ModeGameHint" : "ModeGameDriverHint");
            driverButton.Visibility = kind == DriverKind.Ours || game && kind == DriverKind.None ? Visibility.Visible : Visibility.Collapsed;
            limitPanel.Visibility = game && kind == DriverKind.Ours ? Visibility.Visible : Visibility.Collapsed;
            driverButton.Content = Lang.T(kind == DriverKind.Ours ? "RemoveDriver" : "InstallDriver");
        }

        void ConfigureDriver()
        {
            if (ForceDriver.Kind != DriverKind.Ours) return;
            ForceDriver.SetLimit(store.MaxForce);
            ForceDriver.SetCenterGap((int)Math.Round(OnScreen().GapShare() * 1000));
        }

        void ToggleDriver()
        {
            try
            {
                if (ForceDriver.Kind == DriverKind.Ours) ForceDriver.Uninstall();
                else { ForceDriver.Install(); ConfigureDriver(); }
            }
            catch (Exception ex)
            {
                if (!(ex is IOException) && !(ex is UnauthorizedAccessException) && !(ex is System.Security.SecurityException)) throw;
                Ask(Lang.T("DriverFailed", ex.Message), Lang.T("Close"));
            }
            ShowMode();
        }

        void ShowValues()
        {
            WheelSettings s = OnScreen();
            springText.Text = Percent(s.Spring);
            damperText.Text = Percent(s.Damper);
            frictionText.Text = Percent(s.Friction);
            rangeText.Text = s.Range + "°";
            gapText.Text = s.Gap == 0 ? Lang.T("Off") : s.Gap + "°";
            saveButton.IsEnabled = Unsaved;
            deleteButton.IsEnabled = store.Profiles.Count > 1;
        }

        void ShowGameValues()
        {
            wheel.Game.RoadFeel = store.RoadFeel = (int)Math.Round(road.Value);
            wheel.Game.DriveFeel = store.DriveFeel = (int)Math.Round(drive.Value);
            driveText.Text = Percent(store.DriveFeel);
            wheel.Game.CornerWeight = store.CornerWeight = (int)Math.Round(weight.Value);
            roadText.Text = Percent(store.RoadFeel);
            weightText.Text = Percent(store.CornerWeight);
            store.MaxForce = (int)Math.Round(limit.Value);
            limitText.Text = Percent(store.MaxForce);
            ConfigureDriver();
            gameSetup.Text = Lang.T("GameSetup", wheel.Game.Port);
        }

        static string Percent(int v) { return v == 0 ? Lang.T("Off") : Lang.T("Percent", v); }

        void ProfilePicked()
        {
            var next = profileBox.SelectedItem as Profile;
            if (next == null || next == current) return;
            if (!ResolveUnsaved())
            {
                loading = true;
                profileBox.SelectedItem = current;
                loading = false;
                return;
            }
            Show(next);
            Persist();
        }

        /// <summary>Kaydedilmemiş değişiklik varsa sorar. Kullanıcı vazgeçerse false döner.</summary>
        bool ResolveUnsaved()
        {
            if (!Unsaved) return true;
            int answer = Ask(Lang.T("AskSave", current.Name), Lang.T("Save"), Lang.T("DontSave"), Lang.T("Cancel"));
            if (answer == 0) return SaveCurrent();
            return answer == 1;
        }

        bool SaveCurrent()
        {
            WheelSettings before = current.Settings;
            current.Settings = OnScreen();
            if (!Persist())
            {
                current.Settings = before;
                return false;
            }
            saveButton.IsEnabled = false;
            return true;
        }

        void SaveAs()
        {
            string name = AskName();
            if (name == null) return;
            Profile p = store.Find(name);
            if (p != null)
            {
                if (Ask(Lang.T("AskOverwrite", p.Name), Lang.T("Overwrite"), Lang.T("Cancel")) != 0) return;
                p.Settings = OnScreen();
            }
            else
            {
                p = new Profile(name, OnScreen());
                store.Profiles.Add(p);
            }
            Show(p);
            Persist();
        }

        void DeleteCurrent()
        {
            if (Ask(Lang.T("AskDelete", current.Name), Lang.T("Delete"), Lang.T("Cancel")) != 0) return;
            store.Profiles.Remove(current);
            Show(store.Profiles[0]);
            Persist();
        }

        bool Persist()
        {
            try { store.Save(path); return true; }
            catch (Exception ex)
            {
                if (!(ex is IOException) && !(ex is UnauthorizedAccessException)) throw;
                Ask(Lang.T("SaveFailed", ex.Message), Lang.T("Close"));
                return false;
            }
        }

        void OnClosing(object sender, CancelEventArgs e)
        {
            if (!ResolveUnsaved()) { e.Cancel = true; return; }
            if (saveTimer.IsEnabled) { saveTimer.Stop(); Persist(); }
        }

        /// <summary>Uygulamanın dilinde düğmelerle sorar; basılan düğmenin sırası, vazgeçilirse -1 döner.</summary>
        int Ask(string text, params string[] buttons)
        {
            return ShowDialog(text, null, buttons);
        }

        string AskName()
        {
            var box = new TextBox { Padding = new Thickness(8, 6, 8, 6), MaxLength = 40, Margin = new Thickness(0, 8, 0, 0) };
            AutomationProperties.SetName(box, Lang.T("NewName"));
            return ShowDialog(Lang.T("NewName"), box, Lang.T("Save"), Lang.T("Cancel")) == 0 ? box.Text.Trim() : null;
        }

        int ShowDialog(string text, TextBox input, params string[] captions)
        {
            int result = -1;
            var root = new StackPanel { Margin = new Thickness(20) };
            root.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
            if (input != null) root.Children.Add(input);
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 18, 0, 0)
            };
            root.Children.Add(row);
            var dlg = new Window
            {
                Title = Title, Content = root, Width = 400,
                SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                Background = Window.Background, Foreground = Window.Foreground,
                FontFamily = Window.FontFamily, FontSize = Window.FontSize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            };
            if (Window.IsVisible)
            {
                dlg.Owner = Window;
                dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            for (int i = 0; i < captions.Length; i++)
            {
                int index = i;
                var b = new Button
                {
                    Content = captions[i], Style = (Style)Window.FindResource(typeof(Button)),
                    Margin = new Thickness(i == 0 ? 0 : 8, 0, 0, 0),
                    IsDefault = i == 0, IsCancel = i == captions.Length - 1
                };
                b.Click += delegate { result = index; dlg.Close(); };
                row.Children.Add(b);
            }
            if (input != null)
            {
                var ok = (Button)row.Children[0];
                ok.IsEnabled = false;
                input.TextChanged += delegate { ok.IsEnabled = input.Text.Trim().Length > 0; };
                dlg.Loaded += delegate { input.Focus(); };
            }
            dlg.ShowDialog();
            return result;
        }

        void Refresh()
        {
            WheelStatus st = wheel.Status;
            WheelInput input = st == WheelStatus.Connected ? wheel.Input : null;
            livePanel.Opacity = input == null ? 0.45 : 1;
            double angle = input == null ? 0 : input.Steering * range.Value / 2;
            rotation.Angle = angle;
            angleText.Text = input == null ? "–" : Math.Round(angle) + "°";
            throttle.Value = input == null ? 0 : input.Throttle;
            brake.Value = input == null ? 0 : input.Brake;
            clutch.Value = input == null ? 0 : input.Clutch;

            if (tick % 15 == 0) RefreshStatus();
            if (tick % 15 == 0) ShowMode();
            if (tick++ % 60 == 0) ShowBanner();
        }

        void ShowBanner()
        {
            bool outdated = store.UseGameSettings && ForceDriver.Kind == DriverKind.Ours && ForceDriver.Outdated;
            bool hub = !store.UseGameSettings && (IsRunning("lghub_agent") || IsRunning("LCore"));
            bannerText.Text = Lang.T(outdated ? "RestartGame" : "Banner");
            banner.Visibility = outdated || hub ? Visibility.Visible : Visibility.Collapsed;
        }

        void RefreshStatus()
        {
            GameState g = wheel.Game.State;
            gameDot.Fill = (Brush)new BrushConverter().ConvertFromString(
                g == GameState.Receiving ? "#5CC98A" : g == GameState.PortBusy ? "#E5675C" : "#7C828C");
            gameText.Text = wheel.Game.Suspended ? Lang.T("GameNative") : g == GameState.Receiving ? Lang.T("GameReceiving")
                : g == GameState.PortBusy ? Lang.T("GamePortBusy", wheel.Game.Port) : Lang.T("GameWaiting");
            testButton.IsEnabled = wheel.Status == WheelStatus.Connected;
            switch (wheel.Status)
            {
                case WheelStatus.Connected:
                    SetStatus("#5CC98A", Lang.T("Connected"), Lang.T("ConnectedHint")); break;
                case WheelStatus.SwitchingMode:
                    SetStatus("#F2A33A", Lang.T("Switching"), Lang.T("SwitchingHint")); break;
                case WheelStatus.Ps4Mode:
                    SetStatus("#F2A33A", Lang.T("Ps4"), Lang.T("Ps4Hint")); break;
                case WheelStatus.Error:
                    SetStatus("#E5675C", Lang.T("Error"), wheel.ErrorText); break;
                default:
                    SetStatus("#7C828C", Lang.T("Disconnected"), Lang.T("DisconnectedHint")); break;
            }
        }

        void SetStatus(string color, string text, string hint)
        {
            statusDot.Fill = (Brush)new BrushConverter().ConvertFromString(color);
            statusText.Text = text;
            statusHint.Text = hint;
        }

        static bool IsRunning(string name)
        {
            Process[] ps = Process.GetProcessesByName(name);
            foreach (Process p in ps) p.Dispose();
            return ps.Length > 0;
        }
    }
}
