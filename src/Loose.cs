// Освобождает курсор, если его заперли в границах, а той программы впереди уже нет.
// Запирать курсор умеет любая программа, и если она не отпустила, мышь «упирается» в невидимую стенку.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace NeoRing
{
    static class Loose
    {
        [StructLayout(LayoutKind.Sequential)] public struct RC { public int l, t, r, b; public override string ToString() { return l + "," + t + " " + (r - l) + "x" + (b - t); } }
        [StructLayout(LayoutKind.Sequential)] struct PT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] struct LOOK { public int size, flags; public IntPtr cursor; public PT at; }
        [StructLayout(LayoutKind.Sequential)] struct MON { public int size; public RC all, work; public int flags; }
        [DllImport("user32.dll")] static extern bool GetClipCursor(out RC r);
        [DllImport("user32.dll")] static extern bool ClipCursor(IntPtr r);
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref LOOK i);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RC r);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RC r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref PT p);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromRect(ref RC r, int how);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MON i);
        static RC whole; static bool known; static int bad; public static int Freed;

        static bool Same(RC a, RC b, int gap) { return Math.Abs(a.l - b.l) <= gap && Math.Abs(a.t - b.t) <= gap && Math.Abs(a.r - b.r) <= gap && Math.Abs(a.b - b.b) <= gap; }
        // Запер ли курсор тот, кто сейчас впереди: границы совпадают с его окном или с целым экраном.
        static bool Right(RC c)
        {
            var m = new MON(); m.size = Marshal.SizeOf(m); if (GetMonitorInfo(MonitorFromRect(ref c, 2), ref m) && (Same(c, m.all, 2) || Same(c, m.work, 2))) return true;
            IntPtr h = GetForegroundWindow(); RC w; if (h == IntPtr.Zero) return false; if (GetWindowRect(h, out w) && Same(c, w, 12)) return true;
            var p = new PT(); if (!GetClientRect(h, out w) || !ClientToScreen(h, ref p)) return false; w.l += p.x; w.r += p.x; w.t += p.y; w.b += p.y; return Same(c, w, 12);
        }
        // Зовётся раз в полсекунды. Отпускаем со второго раза подряд: перетаскивание и меню запирают курсор на миг, и это нормально.
        public static void Check()
        {
            RC c; if (!GetClipCursor(out c) || known && Same(c, whole, 0)) { bad = 0; return; }
            int x = GetSystemMetrics(76), y = GetSystemMetrics(77); if (c.l <= x && c.t <= y && c.r >= x + GetSystemMetrics(78) && c.b >= y + GetSystemMetrics(79)) { bad = 0; return; }
            var i = new LOOK(); i.size = Marshal.SizeOf(i); bool hidden = GetCursorInfo(ref i) && i.flags == 0; // игра с видом от первого лица прячет курсор и держит его сама
            if (hidden || GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0 || GetAsyncKeyState(4) < 0 || Right(c)) { bad = 0; return; }
            if (++bad < 2) return; bad = 0; ClipCursor(IntPtr.Zero); RC now; if (!GetClipCursor(out now)) return; whole = now; known = true; if (Same(c, now, 0)) return; Freed++; Note(c);
        }
        // Короткий журнал рядом с программой: когда и какие были границы. Помогает понять, кто запирает курсор.
        static void Note(RC c)
        {
            try { string f = Path.Combine(Path.GetDirectoryName(Config.Exe), "Cursor.log"); if (File.Exists(f) && new FileInfo(f).Length > 20000) File.Delete(f); File.AppendAllText(f, DateTime.Now.ToString("dd.MM HH:mm:ss") + " курсор был заперт в " + c + ", отпущен\r\n", Encoding.UTF8); } catch (Exception) { }
        }
    }
}
