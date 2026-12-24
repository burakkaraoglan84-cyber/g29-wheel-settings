// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

namespace G29Ayar
{
    /// <summary>Forza Horizon "Data Out" paketinden kuvvet için gereken alanlar. Tekerlek sırası: ön sol, ön sağ, arka sol, arka sağ.</summary>
    public class Telemetry
    {
        public const int PacketSize = 324;

        public bool Driving;
        public uint TimeMs;
        public double AccelX, AccelZ, Speed, SmashSpeed;
        public double[] Suspension = new double[4], Surface = new double[4], Slip = new double[4];
        public bool[] Strip = new bool[4];

        public static Telemetry Parse(byte[] b)
        {
            if (b.Length != PacketSize) return null;
            var t = new Telemetry();
            t.Driving = BitConverter.ToInt32(b, 0) != 0;
            t.TimeMs = BitConverter.ToUInt32(b, 4);
            t.AccelX = F(b, 20);
            t.AccelZ = F(b, 28);
            t.SmashSpeed = F(b, 236);
            t.Speed = Math.Abs(F(b, 256));
            for (int i = 0; i < 4; i++)
            {
                t.Suspension[i] = F(b, 68 + 4 * i);
                t.Strip[i] = BitConverter.ToInt32(b, 116 + 4 * i) != 0;
                t.Surface[i] = Math.Abs(F(b, 148 + 4 * i));
                t.Slip[i] = Math.Abs(F(b, 180 + 4 * i));
            }
            return t;
        }

        static double F(byte[] b, int offset)
        {
            float v = BitConverter.ToSingle(b, offset);
            return float.IsNaN(v) || float.IsInfinity(v) ? 0 : v;
        }
    }

    /// <summary>Oyun verisinden titreşim (-1..1) ve ek merkezleme (0..1) üretir.</summary>
    public class FeelSynth
    {
        double surface, surfacePhase, strip, stripPhase, scrub, scrubPhase, bump, hit, weight, fade, cruise, cruisePhase, sway;
        Telemetry last;

        public double Vibration { get; private set; }
        /// <summary>Düz yolda giderken hızla artan titreşim.</summary>
        public double Cruise { get; private set; }
        public double Weight { get { return weight * fade; } }

        public void Step(Telemetry t, double dt)
        {
            if (t != last)
            {
                if (last != null) Impacts(last, t);
                last = t;
            }
            fade = Math.Min(1, fade + dt / 0.3);
            double moving = Clamp(t.Speed / 4);

            // Zemin: toprak, çim, asfalt pürüzü. Karekök küçük değerleri de hissettirir.
            double s = Clamp(Math.Max(t.Surface[0], t.Surface[1]) + 0.3 * Math.Max(t.Surface[2], t.Surface[3]));
            surface = Smooth(surface, 0.55 * Math.Sqrt(s) * moving, dt, 0.03);
            surfacePhase += dt * (14 + 0.5 * Math.Min(t.Speed, 50));

            double st = t.Strip[0] || t.Strip[1] ? 0.6 : t.Strip[2] || t.Strip[3] ? 0.3 : 0;
            strip = Smooth(strip, st * moving, dt, 0.015);
            stripPhase += dt * Math.Max(10, Math.Min(40, t.Speed / 0.9));

            double slip = Math.Max(t.Slip[0], t.Slip[1]);
            scrub = Smooth(scrub, 0.18 * Clamp(slip - 1) * moving, dt, 0.05);
            scrubPhase += dt * 22;

            bump *= Math.Exp(-dt / 0.045);
            hit *= Math.Exp(-dt / 0.12);

            double sum = surface * (0.65 * Sin(surfacePhase) + 0.35 * Sin(surfacePhase * 1.73 + 0.2))
                + strip * Math.Max(-1, Math.Min(1, 2 * Sin(stripPhase)))
                + scrub * Sin(scrubPhase) + bump + hit;
            Vibration = Math.Tanh(sum) * fade;

            bool airborne = t.Suspension[0] < 0.02 && t.Suspension[1] < 0.02 && t.Speed > 5;
            cruise = Smooth(cruise, airborne ? 0 : 0.5 * Math.Pow(Clamp(t.Speed / 40), 0.6) * moving, dt, 0.1);
            cruisePhase += dt * (16 + 0.4 * Math.Min(t.Speed, 60));
            sway += dt;
            // Tekdüze vızıltı olmasın diye gücü yavaşça dalgalanır.
            Cruise = cruise * Sin(cruisePhase) * (0.8 + 0.2 * Sin(sway * 1.3) * Sin(sway * 0.37)) * fade;

            // Viraj ağırlığı: hızla artar, ön tekerlekler kayınca ya da havadayken hafifler.
            double load = airborne ? 0.2 : 1 - 0.65 * Clamp((slip - 0.9) / 1.2);
            weight = Smooth(weight, (0.12 + 0.88 * Math.Pow(Clamp(t.Speed / 35), 0.7)) * load, dt, 0.08);
        }

        void Impacts(Telemetry a, Telemetry b)
        {
            double dt = unchecked(b.TimeMs - a.TimeMs) / 1000.0;
            // Duraklatma ya da ışınlanma sonrası büyük fark darbe sayılmaz.
            if (dt <= 0 || dt > 0.2) return;
            dt = Math.Max(dt, 0.005);
            double left = (b.Suspension[0] - a.Suspension[0]) / dt, right = (b.Suspension[1] - a.Suspension[1]) / dt;
            double twist = left - right, both = (left + right) / 2;
            double kick = 0.10 * Math.Sign(twist) * Math.Max(0, Math.Abs(twist) - 0.8)
                + 0.08 * Math.Sign(both) * Math.Max(0, Math.Abs(both) - 1.5);
            kick = Math.Max(-0.8, Math.Min(0.8, kick)) * Clamp(b.Speed / 4);
            if (Math.Abs(kick) > Math.Abs(bump)) bump = kick;

            double dx = b.AccelX - a.AccelX, dz = b.AccelZ - a.AccelZ;
            double shock = Math.Sqrt(dx * dx + dz * dz);
            double force = Clamp((shock - 25) / 60);
            if (b.SmashSpeed != a.SmashSpeed && b.SmashSpeed > 0) force = Math.Max(force, Clamp(0.25 + b.SmashSpeed / 10));
            if (force > Math.Abs(hit)) hit = (dx < 0 ? -1 : 1) * force;
        }

        static double Sin(double turns) { return Math.Sin(turns * 2 * Math.PI); }
        static double Clamp(double v) { return Math.Max(0, Math.Min(1, v)); }
        static double Smooth(double from, double to, double dt, double tau) { return to + (from - to) * Math.Exp(-dt / tau); }
    }

    public enum GameState { Waiting, Receiving, PortBusy }

    /// <summary>Oyunun gönderdiği veriyi yalnızca bu bilgisayardan dinler ve son hâlini tutar.</summary>
    public class GameFeel : IDisposable
    {
        public const int DefaultPort = 5607;

        class Sample { public Telemetry Data; public DateTime At; }

        public readonly int Port;
        /// <summary>Yüzde olarak güç, 0 kapalı.</summary>
        public volatile int RoadFeel, DriveFeel, CornerWeight;
        /// <summary>Kuvvetleri oyun kendisi veriyorsa üst üste binmesin diye susar.</summary>
        public volatile bool Suspended;
        volatile Sample latest;
        volatile bool stopping, portBusy;
        volatile UdpClient socket;
        long testUntil;
        Thread thread;

        public GameFeel(int port = DefaultPort) { Port = port; }

        public GameState State
        {
            get
            {
                if (portBusy) return GameState.PortBusy;
                Sample s = latest;
                return s != null && (DateTime.UtcNow - s.At).TotalSeconds < 2 ? GameState.Receiving : GameState.Waiting;
            }
        }

        public void Test() { Interlocked.Exchange(ref testUntil, DateTime.UtcNow.AddSeconds(2).Ticks); }

        public bool Testing { get { return DateTime.UtcNow.Ticks < Interlocked.Read(ref testUntil); } }

        /// <summary>Sürüş sırasındaki veri; oyun durmuş, menüde ya da kapalıysa null.</summary>
        public Telemetry Current
        {
            get
            {
                if (Testing)
                {
                    var t = new Telemetry { Driving = true, Speed = 15 };
                    for (int i = 0; i < 4; i++) { t.Surface[i] = 0.5; t.Suspension[i] = 0.5; }
                    return t;
                }
                Sample s = latest;
                return !Suspended && s != null && s.Data.Driving && (DateTime.UtcNow - s.At).TotalMilliseconds < 300 ? s.Data : null;
            }
        }

        public void Start()
        {
            thread = new Thread(Listen);
            thread.IsBackground = true;
            thread.Name = "Forza";
            thread.Start();
        }

        void Listen()
        {
            while (!stopping)
            {
                try
                {
                    using (var u = new UdpClient(new IPEndPoint(IPAddress.Loopback, Port)))
                    {
                        socket = u;
                        portBusy = false;
                        while (!stopping)
                        {
                            var from = new IPEndPoint(IPAddress.Any, 0);
                            Telemetry t = Telemetry.Parse(u.Receive(ref from));
                            if (t != null) latest = new Sample { Data = t, At = DateTime.UtcNow };
                        }
                    }
                }
                catch (ObjectDisposedException) { }
                catch (SocketException ex)
                {
                    if (ex.SocketErrorCode == SocketError.AddressAlreadyInUse || ex.SocketErrorCode == SocketError.AccessDenied) portBusy = true;
                }
                socket = null;
                for (int i = 0; i < 30 && !stopping; i++) Thread.Sleep(100);
            }
        }

        public void Dispose()
        {
            stopping = true;
            UdpClient u = socket;
            if (u != null) u.Close();
        }
    }

    /// <summary>
    /// Titreşim için birkaç milisaniyelik zamanlama. Windows 11, penceresi oyunun arkasında kalan uygulamalarda
    /// bunu yok sayar; o davranış da kapatılır.
    /// </summary>
    static class PreciseTimer
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Throttling { public uint Version, ControlMask, StateMask; }

        [DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms);
        [DllImport("winmm.dll")] static extern int timeEndPeriod(int ms);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr p, int kind, ref Throttling t, int size);

        static bool on;

        public static void Set(bool value)
        {
            if (value == on) return;
            on = value;
            if (!value) { timeEndPeriod(1); return; }
            var t = new Throttling { Version = 1, ControlMask = 1 | 4, StateMask = 0 };
            // Windows 10'un eski sürümleri bunu tanımaz; orada gerek de yok.
            SetProcessInformation(GetCurrentProcess(), 4, ref t, Marshal.SizeOf(t));
            timeBeginPeriod(1);
        }
    }
}
