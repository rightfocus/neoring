// Громкость Windows: сколько сейчас, поставить, выключить звук. Для неонового ползунка под кольцом.
using System;
using System.Runtime.InteropServices;

namespace NeoRing
{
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
        public static bool Read(out double level, out bool mute) { float v = 0; mute = false; ILevel l = Now(); bool ok = l != null && l.GetMasterVolumeLevelScalar(out v) == 0 && l.GetMute(out mute) == 0; level = v; return ok; }
        // Новая громкость включает звук, если он был выключен.
        public static bool Set(double v) { ILevel l = Now(); if (l == null) return false; v = Math.Max(0, Math.Min(1, v)); if (l.SetMasterVolumeLevelScalar((float)v, IntPtr.Zero) != 0) return false; l.SetMute(false, IntPtr.Zero); return true; }
        public static bool Mute(bool on) { ILevel l = Now(); return l != null && l.SetMute(on, IntPtr.Zero) == 0; }
    }
}
