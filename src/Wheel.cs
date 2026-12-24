// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace G29Ayar
{
    /// <summary>Direksiyona gönderilen ayarlar. Yüzdeler 0-100, açı 40-900 derece.</summary>
    public class WheelSettings
    {
        public int Range { get; set; }
        public int Spring { get; set; }
        public int Damper { get; set; }
        public int Friction { get; set; }
        /// <summary>Orta boşluk: ortadan bu kadar derece uzaklaşana kadar çekiş yok.</summary>
        public int Gap { get; set; }

        /// <summary>Boşluğun, ortadan uca olan yola oranı.</summary>
        public double GapShare() { return Math.Min(0.5, 2.0 * Gap / Range); }

        public WheelSettings() { Range = 900; }

        public WheelSettings(int range, int spring, int damper, int friction)
        {
            Range = range; Spring = spring; Damper = damper; Friction = friction;
        }

        public WheelSettings Clamped()
        {
            return new WheelSettings(
                Math.Max(40, Math.Min(900, Range)), Pct(Spring), Pct(Damper), Pct(Friction))
                { Gap = Math.Max(0, Math.Min(30, Gap)) };
        }

        public bool SameAs(WheelSettings o)
        {
            return Range == o.Range && Spring == o.Spring && Damper == o.Damper && Friction == o.Friction && Gap == o.Gap;
        }

        static int Pct(int v) { return Math.Max(0, Math.Min(100, v)); }
    }

    /// <summary>
    /// G29'un 7 baytlık HID komutları. Kaynak: Linux hid-lg4ff ve new-lg4ff sürücüleri.
    /// </summary>
    public static class Protocol
    {
        // Oyunlar genelde ilk efekt yuvalarını kullanır; çakışmayı azaltmak için son ikisi seçildi.
        const byte DamperSlot = 0x40;
        const byte FrictionSlot = 0x80;

        /// <summary>
        /// sent: direksiyona en son gönderilen ayar (yoksa null). Oyunlar da efekt yuvalarını kullandığı için
        /// direnç ve sürtünme yuvalarına yalnızca değerleri değiştiğinde dokunulur; yoksa oyunun kuvvetleri kesilir.
        /// </summary>
        public static List<byte[]> Build(WheelSettings settings, WheelSettings sent = null)
        {
            WheelSettings s = settings.Clamped();
            var list = new List<byte[]>();

            list.Add(Range(s.Range));

            if (s.Gap == 0 && sent != null && sent.Gap > 0) list.Add(StopGapSpring());
            list.AddRange(Spring(s.Spring, s.GapShare()));

            if (sent != null && sent.Damper == s.Damper)
            {
                // Yuva oyunun olabilir, dokunma.
            }
            else if (s.Damper == 0)
            {
                list.Add(Cmd(DamperSlot | 3));
            }
            else
            {
                int k = Math.Max(1, (s.Damper * 15 + 50) / 100);
                list.Add(Cmd(DamperSlot | 1, 0x0c, k, 0, k, 0, 0xff));
            }

            if (sent != null && sent.Friction == s.Friction)
            {
                // Yuva oyunun olabilir, dokunma.
            }
            else if (s.Friction == 0)
            {
                list.Add(Cmd(FrictionSlot | 3));
            }
            else
            {
                int f = s.Friction * 255 / 100;
                list.Add(Cmd(FrictionSlot | 1, 0x0e, f, f, f, 0, 0));
            }
            return list;
        }

        public static byte[] Range(int degrees) { return Cmd(0xf8, 0x81, degrees & 0xff, degrees >> 8); }

        /// <summary>Merkezleme yayı, yüzde olarak.</summary>
        /// <param name="gap">Orta boşluk, 0..0.5. Donanımın kendi yayı bunu bilmediği için ikinci yuvadaki yay kullanılır.</param>
        public static List<byte[]> Spring(int percent, double gap = 0)
        {
            var list = new List<byte[]>();
            if (percent == 0)
            {
                list.Add(Cmd(0xf5));
                if (gap > 0) list.Add(StopGapSpring());
            }
            else
            {
                int mag = percent * 0xffff / 100;
                int a, b;
                if (mag <= 0xaaaa)
                {
                    a = 0x0c * mag;
                    b = 0x80 * mag;
                }
                else
                {
                    a = 0x0c * 0xaaaa + 0x06 * (mag - 0xaaaa);
                    b = 0x80 * 0xaaaa + 0xff * (mag - 0xaaaa);
                }
                a >>= 1;
                int slope = a / 0xaaaa, clip = b / 0xaaaa;
                if (gap > 0)
                {
                    int lo = (int)(1023.5 - gap * 1023.5), hi = (int)(1023.5 + gap * 1023.5);
                    slope = Math.Max(1, slope);
                    list.Add(Cmd(0xf5));
                    list.Add(Cmd(0x21, 0x0b, lo >> 3, hi >> 3, slope << 4 | slope, (hi & 7) << 5 | (lo & 7) << 1, clip));
                }
                else
                {
                    list.Add(Cmd(0xfe, 0x0d, slope, slope, clip));
                    list.Add(Cmd(0x14));
                }
            }
            return list;
        }

        /// <summary>Birinci yuvadaki sabit kuvvet, -127..127. Hızla değiştirilince titreşim olur.</summary>
        public static byte[] Force(int level)
        {
            return Cmd(0x11, 0x08, 0x80 + Math.Max(-127, Math.Min(127, level)), 0x80);
        }

        public static byte[] StopForce() { return Cmd(0x13); }

        public static byte[] StopGapSpring() { return Cmd(0x23); }

        /// <summary>Bütün yuvalardaki kuvvetleri durdurur.</summary>
        public static byte[] StopAll() { return Cmd(0xf3); }

        /// <summary>Uyumluluk modunda açılan G29'u kendi moduna geçirir.</summary>
        public static List<byte[]> SwitchToNative()
        {
            var list = new List<byte[]>();
            list.Add(Cmd(0xf8, 0x0a));
            list.Add(Cmd(0xf8, 0x09, 0x05, 0x01, 0x01));
            return list;
        }

        /// <summary>Uyumluluk modunda tüm eski Logitech direksiyonlar aynı PID'yi kullanır; G29 sürümünden tanınır.</summary>
        public static bool IsG29Version(ushort bcdDevice)
        {
            return (bcdDevice & 0xfff8) == 0x1350 || (bcdDevice & 0xff00) == 0x8900;
        }

        static byte[] Cmd(params int[] bytes)
        {
            var r = new byte[7];
            for (int i = 0; i < bytes.Length; i++) r[i] = (byte)bytes[i];
            return r;
        }
    }

    public enum WheelStatus { Disconnected, SwitchingMode, Ps4Mode, Connected, Error }

    /// <summary>Canlı konum: Steering -1..1, pedallar 0..1.</summary>
    public class WheelInput
    {
        public double Steering, Throttle, Brake, Clutch;
    }

    /// <summary>Bağlantıyı izler ve son istenen ayarı arka planda direksiyona yazar.</summary>
    public class Wheel : IDisposable
    {
        const string IdNative = "vid_046d&pid_c24f";
        const string IdPs4 = "vid_046d&pid_c260";
        const string IdCompat = "vid_046d&pid_c294";

        readonly object gate = new object();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        Thread worker;
        SafeFileHandle handle;
        Reader reader;
        int outputLength;

        WheelSettings desired = new WheelSettings();
        WheelSettings sent;
        bool dirty;
        bool keep;
        volatile bool stopping, resumed;
        /// <summary>Testler için: bağlanır ve okur ama direksiyona hiçbir şey yazmaz.</summary>
        public bool ReadOnly;
        DateTime lastSend, resendAt = DateTime.MaxValue, nextSwitch = DateTime.MinValue;

        public volatile WheelStatus Status = WheelStatus.Disconnected;
        public volatile string ErrorText = "";

        public WheelInput Input
        {
            get { Reader r = reader; return r == null ? null : r.Latest; }
        }

        /// <summary>Oyun verisinden üretilen yol hissi.</summary>
        public readonly GameFeel Game;
        /// <summary>Testler için: komutlar direksiyon yerine buraya gider.</summary>
        public Action<byte[]> Sink;
        readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        FeelSynth synth;
        double lastStep, lastSpring;
        int forceLevel, gameSpring;
        /// <summary>Açıkken oyun sürücüsü susar: kuvvetler bu uygulamanın.</summary>
        EventWaitHandle ownForces;
        bool driverActive;
        public volatile bool GameHasControl;

        public Wheel() : this(new GameFeel()) { }
        public Wheel(GameFeel game) { Game = game; }

        public void Start()
        {
            Game.Start();
            worker = new Thread(Loop);
            worker.IsBackground = true;
            worker.Name = "G29";
            worker.Priority = ThreadPriority.AboveNormal;
            worker.Start();
        }

        public void Apply(WheelSettings s)
        {
            lock (gate) { desired = s.Clamped(); dirty = true; }
            wake.Set();
        }

        /// <summary>Uyku sonrası direksiyon ayarları unutmuş olabilir; hemen ve kalibrasyondan sonra yeniden gönderir.</summary>
        public void Resend()
        {
            resumed = true;
            wake.Set();
        }

        public void Wake() { wake.Set(); }

        public void SetKeep(bool value)
        {
            lock (gate) keep = value;
        }

        public void Dispose()
        {
            Game.Dispose();
            stopping = true;
            wake.Set();
            if (worker != null) worker.Join(1000);
        }

        void Loop()
        {
            while (true)
            {
                // Turun başında oku: kapanış istenmişse son ayar gönderildikten sonra çıkılır.
                bool last = stopping;
                try
                {
                    if (handle != null && reader.Failed) Disconnect();
                    if (handle == null && !last) TryConnect();
                    if (!ReadOnly) WatchDriver();
                    if (handle != null) SendIfNeeded();
                    if (!ReadOnly) ShareForces();
                    if (handle != null) GameStep(last ? null : Game.Current);
                }
                catch (Exception ex)
                {
                    // Kablo çekilirse de buraya düşer; bir sonraki turda yeniden bağlanılır.
                    Disconnect();
                    ErrorText = ex.Message;
                    Status = WheelStatus.Error;
                }
                if (last) break;
                // Yol hissi çalışırken sık, sürüş yokken seyrek.
                bool feel = Game.RoadFeel > 0 || Game.DriveFeel > 0 || Game.CornerWeight > 0 || Game.Testing;
                wake.WaitOne(handle == null ? 1000 : synth != null ? 4 : feel ? 50 : 250);
            }
            Disconnect();
            if (ownForces != null) ownForces.Dispose();
        }

        /// <summary>Oyun sürücüyü bırakmışsa (kapanma ya da çökme) direksiyonda kalan kuvveti temizler.</summary>
        void WatchDriver()
        {
            bool active = ForceDriver.Active, own;
            lock (gate) own = keep;
            if (driverActive && !active && handle != null)
            {
                Send(Protocol.StopAll());
                sent = null;
                lock (gate) dirty = true;
            }
            driverActive = active;
            GameHasControl = active && !own;
        }

        /// <summary>Kendi ayarlarımda oyunun kuvvetlerini susturur, oyun ayarlarında yolu açar.</summary>
        void ShareForces()
        {
            bool own;
            lock (gate) own = keep;
            if (own && ownForces == null)
            {
                bool created;
                ownForces = new EventWaitHandle(false, EventResetMode.ManualReset, ForceDriver.OwnForcesEvent, out created);
                // Sürücü yuvaları birazdan bırakır; ondan sonra kendi ayarlarını yeniden gönder.
                if (driverActive) resendAt = DateTime.UtcNow.AddSeconds(0.7);
            }
            else if (!own && ownForces != null)
            {
                ownForces.Dispose();
                ownForces = null;
            }
        }

        void Send(byte[] cmd)
        {
            if (Sink != null) Sink(cmd);
            else Write(handle, outputLength, cmd);
        }

        /// <summary>Sürüş varsa kuvveti bir adım ilerletir, bitince direksiyonu normal ayarına döndürür.</summary>
        void GameStep(Telemetry t)
        {
            if (ReadOnly) return;
            bool testing = Game.Testing;
            int road = testing ? Math.Max(20, Game.RoadFeel) : Game.RoadFeel, weight = testing ? 0 : Game.CornerWeight;
            int drive = testing ? 0 : Game.DriveFeel;
            if (road == 0 && drive == 0 && weight == 0) t = null;
            int spring;
            double gap;
            lock (gate) { spring = desired.Spring; gap = desired.GapShare(); }
            if (t == null)
            {
                if (synth == null) return;
                synth = null;
                PreciseTimer.Set(false);
                Send(Protocol.StopForce());
                foreach (byte[] c in Protocol.Spring(spring, gap)) Send(c);
                return;
            }
            double now = clock.Elapsed.TotalSeconds;
            if (synth == null)
            {
                synth = new FeelSynth();
                lastStep = now;
                forceLevel = 0;
                gameSpring = spring;
                PreciseTimer.Set(true);
            }
            synth.Step(t, Math.Min(0.05, now - lastStep));
            lastStep = now;

            // En yüksek güçte bile direksiyonun tam kuvveti kullanılmaz.
            int level = (int)Math.Round(Math.Max(-100, Math.Min(100, synth.Vibration * road + synth.Cruise * drive)));
            if (level != forceLevel)
            {
                Send(Protocol.Force(level));
                forceLevel = level;
            }
            int target = Math.Min(100, spring + (int)Math.Round(synth.Weight * weight));
            if (target != gameSpring && now - lastSpring >= 0.05)
            {
                foreach (byte[] c in Protocol.Spring(target, gap)) Send(c);
                gameSpring = target;
                lastSpring = now;
            }
        }

        void SendIfNeeded()
        {
            if (ReadOnly) return;
            DateTime now = DateTime.UtcNow;
            // Kontrol zaten oyundaysa hiçbir yuvaya dokunma, yalnızca dönüş açısını uygula.
            if (GameHasControl && ownForces == null)
            {
                int range;
                lock (gate)
                {
                    if (!dirty && !resumed && now < resendAt) return;
                    dirty = false;
                    range = desired.Range;
                }
                resendAt = resumed ? now.AddSeconds(8) : DateTime.MaxValue;
                resumed = false;
                Send(Protocol.Range(range));
                Thread.Sleep(30);
                return;
            }
            if (resumed)
            {
                resumed = false;
                sent = null;
                resendAt = now.AddSeconds(8);
                lock (gate) dirty = true;
            }
            WheelSettings s;
            lock (gate)
            {
                bool due = dirty || now >= resendAt || (keep && (now - lastSend).TotalSeconds >= 3);
                if (!due) return;
                dirty = false;
                s = desired.Clamped();
                // Sürüşte viraj ağırlığını yinelemeyle bozma.
                if (synth != null) s.Spring = Math.Max(s.Spring, gameSpring);
            }
            if (now >= resendAt)
            {
                resendAt = DateTime.MaxValue;
                sent = null;
            }
            foreach (byte[] c in Protocol.Build(s, sent)) Write(handle, outputLength, c);
            sent = s;
            lastSend = now;
            // Kaydırıcı sürüklenirken direksiyonu komuta boğma.
            Thread.Sleep(30);
        }

        void TryConnect()
        {
            string native = null, compat = null;
            bool ps4 = false;
            foreach (string p in Hid.ListPaths())
            {
                string l = p.ToLowerInvariant();
                if (l.Contains(IdNative) && IsWheelInterface(p)) native = p;
                else if (l.Contains(IdCompat)) compat = p;
                else if (l.Contains(IdPs4)) ps4 = true;
            }

            if (native != null)
            {
                SafeFileHandle h = Hid.Open(native, true);
                try
                {
                    outputLength = Hid.GetCaps(h).OutputReportByteLength;
                    reader = new Reader(native);
                }
                catch { h.Dispose(); throw; }
                handle = h;
                sent = null;
                // Uygulama önceki sefer yarıda kapandıysa kalan kuvveti durdur.
                if (!ReadOnly && !ForceDriver.Active)
                {
                    Write(handle, outputLength, Protocol.StopForce());
                    Write(handle, outputLength, Protocol.StopGapSpring());
                }
                lock (gate) dirty = true;
                // Takılınca kendini kalibre ederken gelen komutu kaçırabilir; bitince bir kez daha gönder.
                resendAt = DateTime.UtcNow.AddSeconds(8);
                ErrorText = "";
                Status = WheelStatus.Connected;
            }
            else if (compat != null && TrySwitch(compat))
            {
                Status = WheelStatus.SwitchingMode;
            }
            else
            {
                Status = ps4 ? WheelStatus.Ps4Mode : WheelStatus.Disconnected;
            }
        }

        static bool IsWheelInterface(string path)
        {
            // G29 birkaç HID arabirimi sunar; biri açılamıyorsa diğerlerini denemeye devam et.
            try
            {
                using (SafeFileHandle h = Hid.Open(path, false))
                {
                    Hid.HIDP_CAPS c = Hid.GetCaps(h);
                    return c.UsagePage == 1 && c.Usage == 4 && c.OutputReportByteLength >= 8;
                }
            }
            catch (Win32Exception) { return false; }
        }

        bool TrySwitch(string path)
        {
            using (SafeFileHandle probe = Hid.Open(path, false))
            {
                if (!Protocol.IsG29Version(Hid.GetVersion(probe))) return false;
            }
            if (ReadOnly || DateTime.UtcNow < nextSwitch) return true;
            nextSwitch = DateTime.UtcNow.AddSeconds(10);
            using (SafeFileHandle h = Hid.Open(path, true))
            {
                int len = Hid.GetCaps(h).OutputReportByteLength;
                foreach (byte[] c in Protocol.SwitchToNative()) Write(h, len, c);
            }
            return true;
        }

        static void Write(SafeFileHandle h, int length, byte[] cmd)
        {
            // İlk bayt rapor numarası (0), ardından komut.
            var buf = new byte[Math.Max(length, cmd.Length + 1)];
            Array.Copy(cmd, 0, buf, 1, cmd.Length);
            int written;
            if (Hid.WriteFile(h, buf, buf.Length, out written, IntPtr.Zero)) return;
            int error = Marshal.GetLastWin32Error();
            if (Hid.HidD_SetOutputReport(h, buf, buf.Length)) return;
            throw new Win32Exception(error);
        }

        void Disconnect()
        {
            Reader r = reader;
            reader = null;
            if (r != null) r.Stop();
            if (handle != null) { handle.Dispose(); handle = null; }
            resendAt = DateTime.MaxValue;
            synth = null;
            PreciseTimer.Set(false);
            if (Status == WheelStatus.Connected) Status = WheelStatus.Disconnected;
        }

        /// <summary>Direksiyon ve pedal konumunu ayrı bir bağlantı üzerinden okur.</summary>
        class Reader
        {
            readonly SafeFileHandle h;
            readonly int length;
            readonly IntPtr preparsed;
            volatile bool stop;
            public volatile bool Failed;
            public volatile WheelInput Latest;

            public Reader(string path)
            {
                h = Hid.Open(path, true);
                try
                {
                    length = Hid.GetCaps(h).InputReportByteLength;
                    if (!Hid.HidD_GetPreparsedData(h, out preparsed)) throw new Win32Exception();
                }
                catch { h.Dispose(); throw; }
                var t = new Thread(Run);
                t.IsBackground = true;
                t.Start();
            }

            public void Stop()
            {
                stop = true;
                // Kablo çekildiyse okuma iş parçacığı bağlantıyı çoktan kapatmış olabilir.
                lock (h)
                {
                    if (!h.IsClosed) Hid.CancelIoEx(h, IntPtr.Zero);
                }
            }

            void Parse(byte[] buf)
            {
                uint x;
                if (!Hid.Value(preparsed, buf, 0x30, out x)) return;
                var i = new WheelInput();
                i.Steering = Math.Max(-1, Math.Min(1, (x - 32767.5) / 32767.5));
                i.Throttle = Pedal(buf, 0x32);
                i.Brake = Pedal(buf, 0x35);
                i.Clutch = Pedal(buf, 0x31);
                Latest = i;
            }

            // Pedallar bırakıldığında 255, tam basıldığında 0 verir.
            double Pedal(byte[] buf, ushort usage)
            {
                uint v;
                return Hid.Value(preparsed, buf, usage, out v) ? 1 - Math.Min(255, v) / 255.0 : 0;
            }

            void Run()
            {
                var buf = new byte[length];
                try
                {
                    // G29 yalnızca bir şey değişince rapor yollar; ilk konumu ayrıca sor.
                    if (Hid.HidD_GetInputReport(h, buf, length)) Parse(buf);
                    int read;
                    while (!stop && Hid.ReadFile(h, buf, length, out read, IntPtr.Zero)) Parse(buf);
                }
                finally
                {
                    Failed = true;
                    lock (h)
                    {
                        Hid.HidD_FreePreparsedData(preparsed);
                        h.Dispose();
                    }
                }
            }
        }
    }

    public static class Hid
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_CAPS
        {
            public ushort Usage, UsagePage;
            public ushort InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
            public ushort N1, N2, N3, N4, N5, N6, N7, N8, N9, N10;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID, ProductID, VersionNumber;
        }

        const int HidpSuccess = 0x00110000;

        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES a);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
        [DllImport("hid.dll")] public static extern bool HidD_FreePreparsedData(IntPtr p);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_GetInputReport(SafeFileHandle h, byte[] b, int len);
        [DllImport("hid.dll", SetLastError = true)] public static extern bool HidD_SetOutputReport(SafeFileHandle h, byte[] b, int len);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, out HIDP_CAPS caps);
        [DllImport("hid.dll")] static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage, out uint value, IntPtr p, byte[] report, int len);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_Interface_List_SizeW(out int len, ref Guid g, string id, int flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_Interface_ListW(ref Guid g, string id, [Out] char[] buffer, int len, int flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool WriteFile(SafeFileHandle h, byte[] b, int len, out int written, IntPtr o);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadFile(SafeFileHandle h, byte[] b, int len, out int read, IntPtr o);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CancelIoEx(SafeFileHandle h, IntPtr o);

        public static string[] ListPaths()
        {
            Guid g;
            HidD_GetHidGuid(out g);
            int len;
            if (CM_Get_Device_Interface_List_SizeW(out len, ref g, null, 0) != 0) return new string[0];
            var buf = new char[len];
            // Araya yeni aygıt girerse çağrı başarısız olur; bir sonraki taramada tekrar denenir.
            if (CM_Get_Device_Interface_ListW(ref g, null, buf, len, 0) != 0) return new string[0];
            return new string(buf).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
        }

        public static SafeFileHandle Open(string path, bool readWrite)
        {
            SafeFileHandle h = CreateFileW(path, readWrite ? 0xC0000000u : 0u, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h.IsInvalid) throw new Win32Exception();
            return h;
        }

        public static ushort GetVersion(SafeFileHandle h)
        {
            var a = new HIDD_ATTRIBUTES();
            a.Size = Marshal.SizeOf(a);
            if (!HidD_GetAttributes(h, ref a)) throw new Win32Exception();
            return a.VersionNumber;
        }

        public static HIDP_CAPS GetCaps(SafeFileHandle h)
        {
            IntPtr p;
            if (!HidD_GetPreparsedData(h, out p)) throw new Win32Exception();
            try
            {
                HIDP_CAPS c;
                if (HidP_GetCaps(p, out c) != HidpSuccess) throw new IOException("HID bilgisi okunamadı.");
                return c;
            }
            finally { HidD_FreePreparsedData(p); }
        }

        public static bool Value(IntPtr preparsed, byte[] report, ushort usage, out uint value)
        {
            return HidP_GetUsageValue(0, 1, 0, usage, out value, preparsed, report, report.Length) == HidpSuccess;
        }
    }
}
