// Свои кнопки и сочетания, которые открывают кольцо: сколько угодно, вдобавок к колёсику и правой кнопке.
// Клавиши Windows отдаёт программе сама (RegisterHotKey), поэтому NeoRing не видит, что печатает человек.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NeoRing
{
    // Mod: 1 Alt, 2 Ctrl, 4 Shift, 8 Win. Vk: код клавиши; 2, 4, 5 и 6 это правая, колёсико и две боковые кнопки мыши.
    class Combo
    {
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
        public int Mod, Vk; public bool Mouse { get { return Vk == 2 || Vk >= 4 && Vk <= 6; } }
        public string Id { get { return Mod + "," + Vk; } }
        public static Combo Parse(string s) { string[] p = (s ?? "").Split(','); int m, v; return p.Length == 2 && int.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out m) && int.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out v) && m < 16 && v > 1 && v < 255 && new Combo { Mod = m, Vk = v }.Bad == null ? new Combo { Mod = m, Vk = v } : null; }
        // Сама по себе такая клавиша при наборе текста не нужна.
        bool Spare { get { return Vk >= 0x70 && Vk <= 0x87 || Vk >= 0xA6 && Vk <= 0xB7 || Vk == 0x13 || Vk == 0x91 || Vk == 0x2C || Vk == 0x5D; } }
        // Почему нельзя, null: можно.
        public string Bad
        {
            get
            {
                if (Vk == 1 || Vk == 0x1B || Vk == 0x0D && Mod == 0) return "Эта кнопка нужна самой Windows";
                if (Vk == 2 || Vk == 4) return Mod == 0 ? "Без Ctrl, Alt или Shift эта кнопка включается в настройках отдельно" : null;
                if (Mouse) return null;
                if ((Mod & 11) == 0 && !Spare) return "Эта клавиша нужна для текста. Добавьте к ней Ctrl, Alt или Win";
                if (Mod == 2 && "ACFNOPSVXYZ".IndexOf((char)Vk) >= 0) return "Это сочетание нужно почти всем программам. Добавьте ещё Alt или Shift";
                if (Mod == 1 && (Vk == 0x73 || Vk == 9 || Vk == 0x20) || Mod == 3 && Vk == 0x2E || Mod == 8 && Vk == 0x4C) return "Это сочетание занято самой Windows";
                return null;
            }
        }
        string Key
        {
            get
            {
                switch (Vk) { case 2: return "правая кнопка мыши"; case 4: return "колёсико"; case 5: return "боковая кнопка мыши (назад)"; case 6: return "боковая кнопка мыши (вперёд)"; case 0x20: return "Пробел"; case 0x13: return "Pause"; case 0x91: return "Scroll Lock"; case 0x2C: return "Print Screen"; case 0x5D: return "Меню"; case 0x25: return "←"; case 0x26: return "↑"; case 0x27: return "→"; case 0x28: return "↓"; }
                if (Vk >= 0x60 && Vk <= 0x69) return "цифровая " + (Vk - 0x60); if (Vk >= 0x30 && Vk <= 0x39 || Vk >= 0x41 && Vk <= 0x5A) return ((char)Vk).ToString();
                if (Vk >= 0xBA && Vk <= 0xE2) { uint c = MapVirtualKey((uint)Vk, 2) & 0x7FFF; if (c > 32) return char.ToUpperInvariant((char)c).ToString(); } return KeyInterop.KeyFromVirtualKey(Vk).ToString();
            }
        }
        public string Name { get { string k = Key; k = (Mod & 2) != 0 || Mod != 0 ? k : char.ToUpper(k[0]) + k.Substring(1); return ((Mod & 2) != 0 ? "Ctrl + " : "") + ((Mod & 1) != 0 ? "Alt + " : "") + ((Mod & 4) != 0 ? "Shift + " : "") + ((Mod & 8) != 0 ? "Win + " : "") + k; } }
        public static int Now() { Func<int, bool> on = k => Native.GetAsyncKeyState(k) < 0; return (on(0x12) ? 1 : 0) | (on(0x11) ? 2 : 0) | (on(0x10) ? 4 : 0) | (on(0x5B) || on(0x5C) ? 8 : 0); }
    }

    static class HotKeys
    {
        public const int Most = 20; const int First = 100; static IntPtr hwnd; static readonly List<int> taken = new List<int>(); static bool on = true;
        static volatile Combo[] list = new Combo[0]; public static Combo[] List { get { return list; } }
        public static volatile Action<Combo> Listen; // окно ждёт, что нажмут; сюда же приходят кнопки мыши из её потока
        public static string Text { get { return string.Join(";", list.Select(c => c.Id)); } set { list = (value ?? "").Split(';').Select(Combo.Parse).Where(c => c != null).GroupBy(c => c.Id).Select(g => g.First()).Take(Most).ToArray(); } }
        public static bool Mine(int id) { return id >= First; }
        static bool Take(int id, Combo c) { return Native.RegisterHotKey(hwnd, id, (uint)c.Mod | 0x4000, (uint)c.Vk); }
        // Вызывается из главного потока. Возвращает то, что Windows не отдала: этим уже пользуется другая программа.
        public static List<Combo> Apply(IntPtr window) { hwnd = window; return Apply(on); }
        public static List<Combo> Apply(bool enabled)
        {
            on = enabled; foreach (int i in taken) Native.UnregisterHotKey(hwnd, i); taken.Clear(); var no = new List<Combo>(); if (!on || hwnd == IntPtr.Zero || Listen != null) return no;
            Combo[] l = list; for (int i = 0; i < l.Length; i++) if (!l[i].Mouse) { if (Take(First + i, l[i])) taken.Add(First + i); else no.Add(l[i]); } return no;
        }
        public static bool Pressed(int vk) { if (!on) return false; int m = Combo.Now(); return list.Any(c => c.Vk == vk && c.Mod == m); }
        public static void Add(Combo c)
        {
            if (c.Bad != null) throw new InvalidOperationException(c.Bad); if (list.Any(x => x.Id == c.Id)) throw new InvalidOperationException("Такое уже есть в списке"); if (list.Length >= Most) throw new InvalidOperationException("В списке уже " + Most + ". Уберите лишнее");
            if (!c.Mouse && hwnd != IntPtr.Zero) { if (!Take(First + Most, c)) throw new InvalidOperationException("«" + c.Name + "» уже занято другой программой. Выберите другое"); Native.UnregisterHotKey(hwnd, First + Most); } Put(list.Concat(new[] { c }).ToArray());
        }
        public static void Remove(Combo c) { Put(list.Where(x => x.Id != c.Id).ToArray()); }
        static void Put(Combo[] l) { Combo[] was = list; list = l; try { Config.Save(); } catch (Exception) { list = was; throw; } finally { Apply(on); } App.Hint(); }
    }

    class KeysWindow : NeoWindow
    {
        readonly StackPanel rows = new StackPanel(); readonly Button add = new Button { Content = "＋ Добавить", HorizontalAlignment = HorizontalAlignment.Left, Focusable = false }; readonly TextBlock say = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) });
        static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } static Brush Wine { get { return new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); } } static Brush Red { get { return new SolidColorBrush(Hue.Rgb(0xC2, 0x2F, 0x80)); } }
        public KeysWindow() : base("Чем открывать кольцо", false)
        {
            Width = 500; SizeToContent = SizeToContent.Height; add.Background = Wine; add.Foreground = Brushes.White; var p = new StackPanel();
            p.Children.Add(new TextBlock { Text = "Добавьте сколько угодно клавиш, сочетаний и кнопок мыши. Первое нажатие открывает кольцо у курсора, второе убирает. Колёсико и правая кнопка работают по-прежнему, они включаются в настройках.", TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Dim, Margin = new Thickness(0, 0, 0, 14) });
            p.Children.Add(new ScrollViewer { Content = rows, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); p.Children.Add(add); p.Children.Add(say); var puck = new Button { Content = "Клавиши шайбы в «Рисовании»…", HorizontalAlignment = HorizontalAlignment.Left, Focusable = false, Margin = new Thickness(0, 14, 0, 0) }; puck.Click += delegate { App.ShowPuckKeys(); }; p.Children.Add(puck); Body = p;
            add.Click += delegate { if (HotKeys.Listen == null) Start(); else Stop(""); }; Deactivated += delegate { if (HotKeys.Listen != null) Stop(""); }; Closed += delegate { Stop(""); }; IsVisibleChanged += delegate { if (!IsVisible) Stop(""); }; Fill();
        }
        void Fill()
        {
            rows.Children.Clear(); foreach (Combo x in HotKeys.List)
            {
                Combo c = x; var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) }; var del = new Button { Content = "✕", Width = 38, Padding = new Thickness(0), ToolTip = "Убрать", Focusable = false }; AutomationProperties.SetName(del, "Убрать " + c.Name); DockPanel.SetDock(del, Dock.Right); del.Click += delegate { try { HotKeys.Remove(c); say.Text = "Убрано: " + c.Name; } catch (Exception ex) { say.Text = "Не сохранилось: " + ex.Message; } Fill(); };
                row.Children.Add(del); row.Children.Add(new TextBlock { Text = c.Name, FontSize = 16, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap }); rows.Children.Add(row);
            }
        }
        void Start() { HotKeys.Listen = c => Dispatcher.BeginInvoke(new Action(delegate { if (HotKeys.Listen != null) Got(c); })); HotKeys.Apply(true); add.Content = "Нажмите клавиши или кнопку мыши…"; add.Background = Red; say.Text = "Передумали: Esc"; Activate(); Focus(); }
        void Stop(string s) { if (HotKeys.Listen == null) return; HotKeys.Listen = null; App.Keys(); add.Content = "＋ Добавить"; add.Background = Wine; say.Text = s; }
        void Got(Combo c) { if (c.Bad != null) { say.Text = c.Bad; return; } Stop(""); try { HotKeys.Add(c); say.Text = "Добавлено: " + c.Name; } catch (Exception ex) { say.Text = ex.Message; } Fill(); }
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (HotKeys.Listen == null) { base.OnPreviewKeyDown(e); return; } e.Handled = true; Key k = e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key; if (e.IsRepeat) return;
            if (k == Key.Escape) { Stop(""); return; } if (k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftAlt || k == Key.RightAlt || k == Key.LeftShift || k == Key.RightShift || k == Key.LWin || k == Key.RWin || k == Key.None || k == Key.DeadCharProcessed) return;
            ModifierKeys m = e.KeyboardDevice.Modifiers; bool win = e.KeyboardDevice.IsKeyDown(Key.LWin) || e.KeyboardDevice.IsKeyDown(Key.RWin); Got(new Combo { Vk = KeyInterop.VirtualKeyFromKey(k), Mod = ((m & ModifierKeys.Alt) != 0 ? 1 : 0) | ((m & ModifierKeys.Control) != 0 ? 2 : 0) | ((m & ModifierKeys.Shift) != 0 ? 4 : 0) | (win ? 8 : 0) });
        }
    }
}
