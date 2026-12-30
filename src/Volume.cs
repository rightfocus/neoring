// Громкость Windows: сколько сейчас, поставить, выключить звук. Для неонового ползунка под кольцом.
using System;
using System.Runtime.InteropServices;

namespace NeoRing
{
    // Уведомление Windows без звука: у обычного ShowBalloonTip такой настройки нет.
    static class Balloon
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        class Data
        {
            public int Size = Marshal.SizeOf(typeof(Data)); public IntPtr Window; public int Id, Flags, Message; public IntPtr Icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip; public int State, Mask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info; public int Timeout;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title; public int InfoFlags; public Guid Item; public IntPtr Big;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(int m, Data d);
        static string Fit(string s, int n) { return s.Length < n ? s : s.Substring(0, n - 2) + "…"; }
        public static bool Show(System.Windows.Forms.NotifyIcon tray, string title, string text)
        {
            var f = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance; var w = typeof(System.Windows.Forms.NotifyIcon).GetField("window", f); var id = typeof(System.Windows.Forms.NotifyIcon).GetField("id", f); if (w == null || id == null) return false;
            return Shell_NotifyIconW(1, new Data { Window = ((System.Windows.Forms.NativeWindow)w.GetValue(tray)).Handle, Id = (int)id.GetValue(tray), Flags = 0x10, Info = Fit(text, 256), Title = Fit(title ?? "", 64), Timeout = 5000, InfoFlags = 0x10 }); // 0x10: без звука
        }
    }
    static class Volume
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Devices { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevices { [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr all); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice { [PreserveSig] int Activate(ref Guid id, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ILevel
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr p); [PreserveSig] int UnregisterControlChangeNotify(IntPtr p); [PreserveSig] int GetChannelCount(out uint n);
            [PreserveSig] int SetMasterVolumeLevel(float db, IntPtr ctx); [PreserveSig] int SetMasterVolumeLevelScalar(float v, IntPtr ctx); [PreserveSig] int GetMasterVolumeLevel(out float db); [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
            [PreserveSig] int SetChannelVolumeLevel(uint n, float db, IntPtr ctx); [PreserveSig] int SetChannelVolumeLevelScalar(uint n, float v, IntPtr ctx); [PreserveSig] int GetChannelVolumeLevel(uint n, out float db); [PreserveSig] int GetChannelVolumeLevelScalar(uint n, out float v);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool on, IntPtr ctx); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool on);
        }
        // Колонки могли сменить, поэтому спрашиваем Windows каждый раз.
        static ILevel Now()
        {
            try { IDevice d; object o; Guid id = typeof(ILevel).GUID; if (((IDevices)new Devices()).GetDefaultAudioEndpoint(0, 1, out d) != 0 || d == null || d.Activate(ref id, 23, IntPtr.Zero, out o) != 0) return null; return o as ILevel; }
            catch (COMException) { return null; } catch (InvalidCastException) { return null; }
        }
        // false: звукового устройства нет.
        public static double[] Fake; // проверка без настоящего звука: громкость и 1, если он выключен
        public static bool Read(out double level, out bool mute) { if (Fake != null) { level = Fake[0]; mute = Fake[1] > 0; return true; } float v = 0; mute = false; ILevel l = Now(); bool ok = l != null && l.GetMasterVolumeLevelScalar(out v) == 0 && l.GetMute(out mute) == 0; level = v; return ok; }
        // Новая громкость включает звук, если он был выключен.
        public static bool Set(double v) { if (Fake != null) { Fake = new[] { Math.Max(0, Math.Min(1, v)), 0 }; return true; } ILevel l = Now(); if (l == null) return false; v = Math.Max(0, Math.Min(1, v)); if (l.SetMasterVolumeLevelScalar((float)v, IntPtr.Zero) != 0) return false; l.SetMute(false, IntPtr.Zero); return true; }
        public static bool Mute(bool on) { if (Fake != null) { Fake = new[] { Fake[0], on ? 1.0 : 0 }; return true; } ILevel l = Now(); return l != null && l.SetMute(on, IntPtr.Zero) == 0; }
    }
}
