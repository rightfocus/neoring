// Масштаб окон: Ctrl и колёсико делают окно со всем содержимым крупнее или мельче, Ctrl+0 возвращает обычный размер.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace NeoRing
{
    // Любой ползунок крутится колёсиком мыши: навёл и крути, вверх больше, вниз меньше.
    static class Wheels
    {
        static bool on; static DateTime page; // page: когда колёсиком листали страницу
        public static void Start()
        {
            if (on) return; on = true; EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(delegate(object s, MouseWheelEventArgs e) { if (Of(e.OriginalSource as DependencyObject) == null) page = DateTime.UtcNow; }), true);
            EventManager.RegisterClassHandler(typeof(Slider), UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(delegate(object s, MouseWheelEventArgs e)
            {
                if (e.Delta == 0 || Keyboard.Modifiers != ModifierKeys.None || NeoWindow.Ctrl) return;
                // Ползунок сам подъехал под мышь, пока листали страницу: листать дальше, а его не трогать.
                if ((DateTime.UtcNow - page).TotalMilliseconds < 400) { page = DateTime.UtcNow; return; }
                e.Handled = true; var x = (Slider)s; x.Value = Next(x, e.Delta / 120.0);
            }));
        }
        static Slider Of(DependencyObject o) { while (o != null && !(o is Slider)) o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o); return (Slider)o; }
        // Доли идут по 5%, крупные числа примерно за 60 делений из края в край. Свой шаг задаёт TickFrequency.
        public static double Next(Slider x, double turns)
        {
            double wide = x.Maximum - x.Minimum; bool own = x.ReadLocalValue(Slider.TickFrequencyProperty) != DependencyProperty.UnsetValue; double step = own ? x.TickFrequency : wide <= 3 ? .05 : Math.Max(1, Math.Round(wide / 60)), v = x.Value + turns * step;
            if (Math.Abs(turns) >= 1) v = wide <= 3 ? Math.Round(v, 2) : Math.Round(v); return Math.Max(x.Minimum, Math.Min(x.Maximum, Math.Round(v, 4)));
        }
    }
    // Какой масштаб человек выбрал для каждого вида окон.
    static class Scales
    {
        static Dictionary<string, double> all; static DispatcherTimer save;
        static string Path1 { get { return Path.Combine(Path.GetDirectoryName(Config.Exe), "Scales.json"); } }
        static Dictionary<string, double> All
        {
            get
            {
                if (all != null) return all; try { if (File.Exists(Path1)) all = new JavaScriptSerializer().Deserialize<Dictionary<string, double>>(File.ReadAllText(Path1, Encoding.UTF8)); } catch (Exception) { } // испорченный файл: окна обычного размера
                return all ?? (all = new Dictionary<string, double>());
            }
        }
        public static double Fit(double z) { return z > 0 ? Math.Max(NeoWindow.Finest, Math.Min(NeoWindow.Largest, z)) : 1; }
        public static double Get(string who) { double z; return All.TryGetValue(who, out z) ? Fit(z) : 1; }
        public static void Set(string who, double z)
        {
            if (Math.Abs(z - 1) < .005) All.Remove(who); else All[who] = Math.Round(z, 3);
            if (save == null) { save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) }; save.Tick += delegate { save.Stop(); Keep(); }; } save.Stop(); save.Start();
        }
        static void Keep()
        {
            try { string t = Path1 + ".tmp"; File.WriteAllText(t, new JavaScriptSerializer().Serialize(All), new UTF8Encoding(false)); if (File.Exists(Path1)) File.Replace(t, Path1, null); else File.Move(t, Path1); }
            catch (Exception ex) { App.Notify("Масштаб окна не запомнился", ex.Message); }
        }
    }

    partial class NeoWindow
    {
        public const double Finest = .5, Largest = 2;
        double own = 1; Size? wish; Size gave; // own: масштаб, выбранный человеком; wish: обычный размер окна, пока экран не даёт ему вырасти; gave: какой размер мы поставили сами
        TextBlock badge; Border badge1; DispatcherTimer calm1;
        protected double Own { get { return own; } }
        protected virtual bool Scalable { get { return true; } } // false: у окна свой способ менять масштаб
        protected virtual string Kind { get { return GetType() == typeof(NeoWindow) ? null : GetType().Name; } } // null: масштаб не запоминается
        protected virtual void Rescaled(double was) { }
        public static bool Ctrl { get { return (Keyboard.Modifiers & ModifierKeys.Control) != 0 || Native.GetAsyncKeyState(0x11) < 0; } } // окно может быть не впереди, тогда клавиши надо спросить у Windows
        static double Un(double v, double z) { return 2 * NeoFrame.Pad + (v - 2 * NeoFrame.Pad) / z; }

        void ScaleWatch()
        {
            Wheels.Start();
            Loaded += delegate { if (Scalable && !Quiet && Kind != null && own == 1) { double z = Scales.Get(Kind); if (z != 1) Own1(z, null); } };
            PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e) { if (e.Delta == 0 || !Ctrl || (Keyboard.Modifiers & (ModifierKeys.Alt | ModifierKeys.Shift)) != 0) return; if (Wheeled(e)) e.Handled = true; };
            PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (Scalable && (e.Key == Key.D0 || e.Key == Key.NumPad0) && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; Own2(1, null); } };
        }
        // Одно деление колёсика. false: пусть колёсико достанется тому, над чем стоит мышь.
        protected virtual bool Wheeled(MouseWheelEventArgs e) { if (Scalable) Own2(Turned(zoomed, e.Delta), e.GetPosition(this)); return true; }
        // У тачпада шаги мельче, чем у колёсика. Мимо ровных 100% не проскакиваем.
        protected static double Turned(double z, int delta) { double n = z * Math.Pow(1.1, Math.Max(-3, Math.Min(3, delta / 120.0))); return z < .995 && n > 1 || z > 1.005 && n < 1 || Math.Abs(n - 1) < .02 && Math.Abs(z - 1) > .025 ? 1 : n; }
        void Own2(double z, Point? at)
        {
            if (Moving || !IsLoaded) return; Own1(z, at); kept = true; if (Kind != null) Scales.Set(Kind, own); Shown(own); Soon1();
        }
        // Крупнее экрана окно не станет: содержимое растёт, пока помещается самое нужное. at: место под мышью, оно остаётся под мышью.
        void Own1(double z, Point? at)
        {
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX, was = zoomed; var mi = new Native.MONITORINFO(); mi.size = System.Runtime.InteropServices.Marshal.SizeOf(mi); Native.RECT me = Box(this);
            if (!Native.GetMonitorInfo(Native.MonitorFromPoint(new Native.POINT { X = (me.L + me.R) / 2, Y = (me.T + me.B) / 2 }, 2), ref mi)) return; double maxW = (mi.work.R - mi.work.L) / dpi, maxH = (mi.work.B - mi.work.T) / dpi, all1 = maxW; if (Ring.HasValue && Cross(Ring.Value, mi.work)) maxW = Math.Max(Ring.Value.L - mi.work.L, mi.work.R - Ring.Value.R) / dpi; // рядом с кольцом места меньше
            Size least = least0 ?? new Size(MinWidth, MinHeight); least = new Size(Math.Max(0, Un(least.Width, own)), Math.Max(0, Un(least.Height, own))); double top = Largest;
            if (least.Width > 2 * NeoFrame.Pad) top = Math.Min(top, (maxW - 2 * NeoFrame.Pad) / (least.Width - 2 * NeoFrame.Pad)); if (least.Height > 2 * NeoFrame.Pad) top = Math.Min(top, (maxH - 2 * NeoFrame.Pad) / (least.Height - 2 * NeoFrame.Pad));
            bool wAuto = SizeToContent == SizeToContent.Width || SizeToContent == SizeToContent.WidthAndHeight, hAuto = SizeToContent == SizeToContent.Height || SizeToContent == SizeToContent.WidthAndHeight;
            if (wAuto || ResizeMode != ResizeMode.CanResize) top = Math.Min(top, was * (maxW - 2 * NeoFrame.Pad) / Math.Max(1, ActualWidth - 2 * NeoFrame.Pad)); if (hAuto || ResizeMode != ResizeMode.CanResize) top = Math.Min(top, was * (maxH - 2 * NeoFrame.Pad) / Math.Max(1, ActualHeight - 2 * NeoFrame.Pad)); // такие окна не прокручиваются
            if (z > was) top = Math.Max(top, was); // окно и так во весь экран: крупнее нельзя, но и мельче от этого не станет
            z = Math.Max(Finest, Math.Min(Math.Max(Finest, top), z)); if (Math.Abs(z - was) < .001 && Math.Abs(z - own) < .001) return;
            double w0 = full.HasValue ? full.Value.Width : Width, h0 = full.HasValue ? full.Value.Height : Height; if (!wish.HasValue || Math.Abs(gave.Width - w0) > 1 || Math.Abs(gave.Height - h0) > 1) wish = new Size(double.IsNaN(w0) ? w0 : Un(w0, was), double.IsNaN(h0) ? h0 : Un(h0, was));
            double x = Left, y = Top, aw = ActualWidth, ah = ActualHeight; Point p = at ?? new Point(aw / 2, ah / 2);
            fitting = true;
            try
            {
                own = z; least0 = null; was0 = null; wide = 0; SetZoom(z); MinWidth = MinHeight = 0; if (!double.IsInfinity(MaxWidth)) MaxWidth = Scaled(Un(MaxWidth, was), z); if (!double.IsInfinity(MaxHeight)) MaxHeight = Scaled(Un(MaxHeight, was), z);
                double w = Math.Min(maxW, Scaled(wish.Value.Width, z)), h = Math.Min(maxH, Scaled(wish.Value.Height, z)); if (full.HasValue) full = new Rect(full.Value.X, full.Value.Y, w, h); else { if (!wAuto && !double.IsNaN(w)) Width = w; if (!hAuto && !double.IsNaN(h)) Height = h; } gave = new Size(w, h);
                MinWidth = least.Width > 2 * NeoFrame.Pad ? Scaled(least.Width, z) : 0; MinHeight = least.Height > 2 * NeoFrame.Pad ? Scaled(least.Height, z) : 0; Rescaled(was); UpdateLayout();
            }
            finally { fitting = false; }
            if (full.HasValue || double.IsNaN(x)) return; x += p.X * (1 - ActualWidth / Math.Max(1, aw)); y += p.Y * (1 - ActualHeight / Math.Max(1, ah)); double l = mi.work.L / dpi, t = mi.work.T / dpi;
            Left = Math.Max(l, Math.Min(l + all1 - ActualWidth, x)); Top = Math.Max(t, Math.Min(t + maxH - ActualHeight, y));
        }
        // Окно вернулось с прошлого раза уже нужного размера: меняется только содержимое.
        protected void Born(double z) { z = Scales.Fit(z); double w = MinWidth, h = MinHeight; own = z; SetZoom(z); if (w > 0) MinWidth = Scaled(w, z); if (h > 0) MinHeight = Scaled(h, z); Rescaled(1); }
        // Колёсико остановилось: если окно наехало на кольцо, оно отойдёт.
        protected void Soon1() { if (calm1 == null) { calm1 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) }; calm1.Tick += delegate { calm1.Stop(); if (badge1 != null) badge1.Visibility = Visibility.Collapsed; if (!IsVisible || away) return; bool ours = wish.HasValue && Math.Abs(gave.Width - Width) < 1 && Math.Abs(gave.Height - Height) < 1; Arrange(); if (ours) gave = new Size(Width, Height); }; } calm1.Stop(); calm1.Start(); }
        protected void Shown(double z)
        {
            if (badge1 == null)
            {
                badge = new TextBlock { FontSize = 15, Foreground = Brushes.White }; badge1 = new Border { Child = badge, CornerRadius = new CornerRadius(15), Padding = new Thickness(14, 5, 14, 6), Background = new SolidColorBrush(Hue.Argb(0xF0, 0x14, 0x50, 0x6A)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, NeoFrame.Pad + 12), IsHitTestVisible = false }; skin.Children.Add(badge1);
            }
            badge.Text = Math.Round(z * 100) + "%"; badge1.Visibility = Visibility.Visible;
        }
    }
}
