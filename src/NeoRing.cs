// NeoRing: радиальное меню вокруг курсора по удержанию колёсика мыши.
// Код рассчитан на компилятор C# 5, встроенный в Windows (см. build.ps1).
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;

[assembly: AssemblyTitle("NeoRing")]
[assembly: AssemblyProduct("NeoRing")]
[assembly: AssemblyVersion("2.1.64.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace NeoRing
{
    static class Native
    {
        public delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)]
        public struct MSLL { public POINT pt; public uint data, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO { public int size; public RECT mon, work; public uint flags; }

        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string n);
        [DllImport("user32.dll")] public static extern void mouse_event(uint f, int x, int y, int d, UIntPtr extra);
        [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint f, UIntPtr extra);
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, uint f);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
        [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int what, ref int v, int size);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern bool LockWorkStation();
        [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")] static extern uint GetDoubleClickTime();
        public static readonly int DoubleMs = (int)GetDoubleClickTime();
        [StructLayout(LayoutKind.Sequential)]
        struct GUITHREAD { public int size; public uint flags; public IntPtr active, focus, capture, menu, move, caret; public RECT rc; }
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref GUITHREAD i);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        // Первый из двух щелчков успел открыть меню программы: закрываем его, чтобы не осталось под кольцом.
        public static void HideMenu() { var i = new GUITHREAD(); i.size = Marshal.SizeOf(i); if (GetGUIThreadInfo(0, ref i) && i.menu != IntPtr.Zero) PostMessage(i.menu, 0x1F, IntPtr.Zero, IntPtr.Zero); }
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int k);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int s);

        public static void Keys(params byte[] vks)
        {
            foreach (byte k in vks) keybd_event(k, 0, 0, UIntPtr.Zero);
            for (int i = vks.Length - 1; i >= 0; i--) keybd_event(vks[i], 0, 2, UIntPtr.Zero);
        }
    }

    class Item
    {
        public string Glyph, Name, Type, Target; public int Row; // Row: ряд кольца, 0 внутренний
        public Item Copy() { return new Item(Glyph, Name, Type, Target) { Row = Row }; }
        public Item(string g, string n, string t, string x) { Glyph = g; Name = n; Type = t; Target = x; }
    }

    // Значки, которых нет в шрифте Windows: рисуются линиями на поле 24 на 24.
    static class Pics
    {
        public const string Guitar = "\uEFF1", Piano = "\uEFF0", Pill = "\uEFF2", Studio = "\uEFF3", Tasks = "\uEFF4", Record = "\uEFF5", Text = "\uEFF6", Draw = "\uEFF7", Tennis = "\uEFF8"; public static readonly string[] All = { Piano, Guitar, Pill, Studio, Tasks, Record, Text, Draw, Tennis };
        const string StudioPath = "M3,14V11A9,9 0 0 1 21,11V14 M3,13.2H4.6A1.4,1.4 0 0 1 6,14.6V18.1A1.4,1.4 0 0 1 4.6,19.5H4.4A1.4,1.4 0 0 1 3,18.1Z M21,13.2H19.4A1.4,1.4 0 0 0 18,14.6V18.1A1.4,1.4 0 0 0 19.4,19.5H19.6A1.4,1.4 0 0 0 21,18.1Z M12,6.8A2.1,2.1 0 0 1 14.1,8.9V12.7A2.1,2.1 0 0 1 9.9,12.7V8.9A2.1,2.1 0 0 1 12,6.8Z M8.3,12.4A3.7,3.7 0 0 0 15.7,12.4 M12,16.1V19.5 M9.8,19.5H14.2", PillPath = "M10.5,20.5L20.5,10.5A4.95,4.95 0 1 0 13.5,3.5L3.5,13.5A4.95,4.95 0 1 0 10.5,20.5Z M8.5,8.5L15.5,15.5", PianoPath = "M2,4H22V20H2Z M8.7,13V20 M15.3,13V20 M6.7,4V13H10.7V4 M13.3,4V13H17.3V4", GuitarPath = "M11.0,10.9C11.2,9.4 11.4,7.6 10.4,7.2C9.2,6.6 8.4,8.8 7.7,9.9C6.9,11.1 5.4,10.6 3.7,12.2C1.6,14.2 2.6,17.1 5.4,19.6C8.2,22.1 11.1,22.8 12.9,20.5C14.3,18.7 13.6,17.2 14.6,16.4C15.5,15.8 16.6,14.9 16.0,14.0C15.3,13.2 14.2,13.2 13.2,13.4 M8.7,14.2L17.0,4.9M10.4,15.7L18.7,6.4 M17.0,4.9L19.2,1.5L22.4,3.6L18.7,6.4 M7.6,13.4L11.3,16.8M5.5,15.7L9.2,19.1 M18.7,2.2L17.6,1.2M17.7,3.8L16.6,2.8";
        static readonly Geometry piano = Geometry.Parse(PianoPath), guitar = Geometry.Parse(GuitarPath), pill = Geometry.Parse(PillPath), studio = Geometry.Parse(StudioPath), tasks = Geometry.Parse("M6.5,8.8A5.5,5.5 0 0 1 17.5,8.8 M4.8,8.8H19.2 M10.4,3.7V6.2 M13.6,3.7V6.2 M7.7,8.8V9.8A4.3,4.3 0 0 0 16.3,9.8V8.8 M4,20.8A8,4.9 0 0 1 20,20.8Z M9,16.3V20.8 M15,16.3V20.8 M9,18.6H15"), draw = Geometry.Parse("M12.5,21A9,9 0 1 1 21,12C21,14.6 19,15.6 17,15.6H15.2A2,2 0 0 0 13.9,19C14.7,19.9 14,21 12.5,21Z M7.6,11.4A1.1,1.1 0 0 1 7.6,13.6A1.1,1.1 0 0 1 7.6,11.4Z M10.4,6.9A1.1,1.1 0 0 1 10.4,9.1A1.1,1.1 0 0 1 10.4,6.9Z M15.2,7.6A1.1,1.1 0 0 1 15.2,9.8A1.1,1.1 0 0 1 15.2,7.6Z"), text = Geometry.Parse("M6.5,2.5H14.5L19.5,7.5V20A1.5,1.5 0 0 1 18,21.5H6A1.5,1.5 0 0 1 4.5,20V4A1.5,1.5 0 0 1 6,2.5Z M14.5,2.5V7.5H19.5 M7.8,11H16.2 M7.8,14.3H16.2 M7.8,17.6H13"), record = Geometry.Parse("M4.5,4H19.5A1.5,1.5 0 0 1 21,5.5V15A1.5,1.5 0 0 1 19.5,16.5H4.5A1.5,1.5 0 0 1 3,15V5.5A1.5,1.5 0 0 1 4.5,4Z M12,16.5V20 M8,20H16 M12,7.2A3,3 0 0 1 12,13.2A3,3 0 0 1 12,7.2Z M12,9.2A1,1 0 0 1 12,11.2A1,1 0 0 1 12,9.2Z");
        static readonly Geometry tennis = Geometry.Parse("M9.7,14.3C6.9,11.5 7.3,7.2 10,4.6C12.9,1.8 17,1.6 19.7,4.3C22.4,7 22.2,11.1 19.4,14C16.8,16.7 12.5,17.1 9.7,14.3Z M8.9,11.9C10.8,12.2 11.8,13.2 12.1,15.1 M9.7,14.3L3.6,20.4 M6.6,17.4A0.1,0.1 0 0 1 6.6,17.5 M19.2,18A1.9,1.9 0 0 1 19.2,21.8A1.9,1.9 0 0 1 19.2,18Z");
        public static Geometry Get(string s) { return s == Piano ? piano : s == Guitar ? guitar : s == Pill ? pill : s == Studio ? studio : s == Tasks ? tasks : s == Record ? record : s == Text ? text : s == Draw ? draw : s == Tennis ? tennis : MyIcons.Get(s); }
        // Значок из шрифта показывается буквой, а нарисованный линиями.
        class Shape : System.Windows.Data.IValueConverter
        {
            public object Convert(object v, Type t, object kind, CultureInfo c) { Geometry g = Get(v as string); if (t == typeof(Geometry)) return g; return (g == null) == ((string)kind == "t") ? Visibility.Visible : Visibility.Hidden; }
            public object ConvertBack(object v, Type t, object kind, CultureInfo c) { throw new NotSupportedException(); }
        }
        public static DataTemplate Template
        {
            get
            {
                var look = new Shape(); var g = new FrameworkElementFactory(typeof(Grid)); var t = new FrameworkElementFactory(typeof(TextBlock), "t"); t.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding()); t.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding { Converter = look, ConverterParameter = "t" }); g.AppendChild(t);
                var p = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path)); p.SetValue(FrameworkElement.WidthProperty, 17.0); p.SetValue(FrameworkElement.HeightProperty, 17.0); p.SetValue(System.Windows.Shapes.Shape.StretchProperty, Stretch.Uniform); p.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left); p.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 1.3);
                p.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding { ElementName = "t", Path = new PropertyPath(System.Windows.Documents.TextElement.ForegroundProperty) }); p.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding { Converter = look, ConverterParameter = "p" }); p.SetBinding(System.Windows.Shapes.Path.DataProperty, new System.Windows.Data.Binding { Converter = look }); g.AppendChild(p); return new DataTemplate { VisualTree = g };
            }
        }
    }

    static class Config
    {
        public const int HoldMs = 200, RightMs = 500, Count = 40, Shown1 = 23; // Count: сколько кнопок помещается в кольце, Shown1: сколько из них есть с самого начала
        public static readonly string Exe = Assembly.GetExecutingAssembly().Location;
        internal static readonly string FilePath = Path.Combine(Path.GetDirectoryName(Exe), "NeoRing.ini");
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static List<Item> Items = Defaults();
        public const double Least = .5; public static double Size = 1; // размер кольца на экране: от половины до обычного
        public static volatile bool Instant, Right = true, Wheel = true; // Wheel: кольцо открывает колёсико. Right: кольцо открывают двойной щелчок и долгое удержание правой кнопки
        // Чем соединять кольцо с рабочими областями.
        public static readonly string[][] LineTypes = { new[]{"rope","Канатик"}, new[]{"rays","Лучи пунктиром"}, new[]{"none","Без линий"} };
        public static string Colors = "neon"; // цветовая гамма, см. Hue
        public static string Code = ""; // папка с кодом программы, которую меняет окно «Изменить NeoRing»
        public static int Agree; // шаги ИИ на сервере. 0: спрашивать об изменениях, 1: только об опасных, 2: всегда соглашаться
        public static string Lines = "rope"; public static bool Money = true; // Money: показывать сумму сбережений у кольца
       
        public static volatile string Ai = "claude"; // кто отвечает: claude или grok

        // код действия, название, подсказка в меню
        public static readonly string[][] Types = {
            new[]{"run","Открыть программу, папку или сайт","Открыть"},
            new[]{"browser","Браузер","Сайты внутри NeoRing"},
            new[]{"music","Музыка: пауза / играть","Пауза / играть"},
            new[]{"player","Плеер","Что играет сейчас: YouTube, YouTube Music и другие"},
            new[]{"next","Музыка: следующий трек","Следующий трек"},
            new[]{"volume","Громкость: ползунок и колёсико","Щёлкните и крутите колёсико"},
            new[]{"shot","Скриншот области","Выделите область, снимок откроется в Paint"},
            new[]{"record","Запись экрана или звука","Весь экран, область или только звук"},
            new[]{"clip","Журнал буфера обмена (Win+V)","Журнал буфера обмена"},
            new[]{"desktop","Свернуть всё","Показать рабочий стол"},
            new[]{"lock","Заблокировать компьютер","Заблокировать компьютер"},
            new[]{"notes","Заметки","Мои заметки"},
            new[]{"life","Улучшить жизнь: заметки и ИИ","Заметки и подсказки ИИ"},
            new[]{"guide","Что дальше? Подсказка ИИ по окну","ИИ посмотрит на окно и подскажет шаг"},
            new[]{"memory","Общая память: снимки и промты","Снимки и промты"},
            new[]{"webcam","ВебКамера","Камера телефона: фото и видео"},
            new[]{"photo","Сделать фото","Камера: посмотреть на себя и снять"},
            new[]{"remind","Напоминания","О чём и когда напомнить"},
            new[]{"templates","Шаблоны действий","Программы, папки и файлы одним нажатием"},
            new[]{"claude","Claude Code: сессии","Создать сессию и управлять"},
            new[]{"grok","Grok Build: сессии","Создать сессию и управлять"},
            new[]{"cursor","Cursor: сессии","Создать сессию и управлять"},
            new[]{"money","Сбережения, доходы и расходы","Сколько есть и куда уходит"},
            new[]{"saver","Информация про вашу жизнь","День по телефону, планы, траты, советы"},
            new[]{"act","Выполнить действия","Просьба словами: найти, написать, отправить"},
            new[]{"tuner","Гитарный тюнер","Настроить гитару по микрофону"},
            new[]{"piano","Пианино","Сыграть и записать мелодию"},
            new[]{"studio","Студия: запись вокала","Музыка, вокал и живой звук с микрофона"},
            new[]{"crypto","Криптовалюты: Binance и HTX","Свои монеты и баланс на биржах"},
            new[]{"feel","Рассказать о самочувствии","Как вы и что происходит в жизни"},
            new[]{"meds","Медикаменты","Что принять, напоминания и отметки"},
            new[]{"board","Таск трекер","Нужно сделать, делаю, сделано"},
            new[]{"map","Карта жизни","Сон, шаги, телефон и траты по дням"},
            new[]{"server","Сервер (VDS)","Управление добавленными серверами"},
            new[]{"voice","Голосовая команда","Скажите, что сделать"},
            new[]{"console","Консоль: PowerShell и другие","Терминал и сохранённые команды"},
            new[]{"games","Создание игр","Редактор игр: карта, игрок, фигуры и ИИ"},
            new[]{"tennis","Настольный теннис","Телефон вместо ракетки или мышка"},
            new[]{"widget","Окошко с программой","Любая программа как виджет на экране"},
            new[]{"glovo","Глово","Траты на продукты: строкой или со снимков заказа"},
            new[]{"sounds","Генерация звуков","Голоса персонажей и эффекты"},
            new[]{"text","Текстовый документ","Окошко с текстом, можно закрепить на экране"},
            new[]{"draw","Рисование","Кисть, неон, фигуры и заливка"},
            new[]{"sessions","Сессии","Claude Code, Grok Build и Cursor"},
            new[]{"change","Изменить NeoRing","Просьба словами: что поменять в программе"},
            new[]{"settings","Настройки","Кнопки, цвета, клавиши, телефон"},
            new[]{"tidy","Оптимизировать окна","ИИ предложит места и размеры"},
            new[]{"none","Скрыть сектор",""}
        };

        public static List<Item> Defaults()
        {
            var l = new List<Item> {
                new Item("\uE774","Браузер","browser",""),
                new Item("\uE8B7","Папки","run","explorer.exe"),
                new Item("\uEC4F","Музыка","music",""),
                new Item("\uE8B8","Скриншот","shot",""),
                new Item(Pics.Studio,"Студия","studio",""),
                new Item("\uE767","Громкость","volume",""),
                new Item("\uE70B","Заметки","notes",""),
                new Item("\uE72E","Блокировка","lock",""),
                new Item("\uEB51","Улучшить жизнь","life",""),
                new Item("\uE897","Что дальше?","guide",""),
                new Item("\uE8F1","Память","memory",""),
                new Item("\uE968","Сервер","server",""),
                new Item("\uE720","Голос","voice",""),
                new Item("\uE722","Фото","photo",""),
                new Item(Pics.Guitar,"Тюнер","tuner",""),
                new Item(Pics.Piano,"Пианино","piano",""),
                new Item("\uE76E","Самочувствие","feel",""),
                new Item(Pics.Pill,"Медикаменты","meds",""),
                new Item(Pics.Tasks,"Таск трекер","board",""),
                new Item("\uE756","Консоль","console",""),
                new Item(Pics.Record,"Запись экрана","record",""),
                new Item(Pics.Text,"Текстовый документ","text",""),
                new Item(Pics.Draw,"Рисование","draw",""),
                new Item("\uE768","Плеер","player","")
            };
            while (l.Count < Count) l.Add(new Item("\uE734", "", "none", "")); return l; // свободные места для кнопок, которые перенесут из поля под кольцом
        }
        public static string Hint(Item i)
        {
            if (i.Type == "run") return i.Target;
            foreach (var t in Types) if (t[0] == i.Type) return t[2];
            return "";
        }
        public static List<Item> Visible(List<Item> l) { return l.Where(i => i.Type != "none").OrderBy(i => i.Row).ToList(); } // по рядам, от внутреннего к внешнему
        public const int MostRows = 3;
        // Пустых рядов не бывает: номера идут подряд.
        public static void Pack(List<Item> l) { var rows = l.Where(i => i.Type != "none").Select(i => i.Row).Distinct().OrderBy(r => r).ToList(); foreach (Item i in l) i.Row = Math.Max(0, rows.IndexOf(i.Row)); }
        public static int Levels(List<Item> l) { return Math.Max(1, l.Where(i => i.Type != "none").Select(i => i.Row + 1).DefaultIfEmpty(1).Max()); }
        // Разложить кнопки поровну: внутри чуть меньше, чем снаружи, потому что внешний ряд длиннее.
        public static void Spread(List<Item> l, int rows) { var v = Visible(l); double sum = 0; for (int r = 0; r < rows; r++) sum += 2 + r; int at = 0; double part = 0; for (int r = 0; r < rows; r++) { part += 2 + r; int to = r == rows - 1 ? v.Count : (int)Math.Round(v.Count * part / sum); for (; at < to; at++) v[at].Row = r; } Pack(l); }
        // Кнопки кольца переставили мышкой. Скрытые строки настроек остаются на своих местах.
        public static event Action<int, int, int> Moved; // какая видимая кнопка, куда встала и в каком ряду
        // row: новый ряд, -1 прежний. to: место среди видимых кнопок уже без пустых рядов.
        public static List<Item> Shifted(List<Item> source, int from, int to, int row) { var all = source.Select(i => i.Copy()).ToList(); var v = Visible(all); if (from < 0 || to < 0 || from >= v.Count || to >= v.Count) return all; Item x = v[from]; v.RemoveAt(from); if (row >= 0) { Pack(v); x.Row = Math.Min(row, MostRows - 1); } v.Insert(to, x); int k = 0; var l = all.Select(i => i.Type == "none" ? i : v[k++]).ToList(); Pack(l); return l; }
        // Кнопка пришла из поля под кольцом или ушла туда. Меняется одна строка настроек, остальные стоят как стояли.
        public static event Action<int, Item> Swapped; static void Swap(int slot, List<Item> l) { var was = Items; Items = l; try { Save(); } catch (Exception) { Items = was; throw; } var s = Swapped; if (s != null) s(slot, l[slot]); }
        public static bool Room { get { return Items.Any(i => i.Type == "none"); } } public const int Fewest = 3;
        public static int Have(Item x) { return Visible(Items).FindIndex(i => i.Type == x.Type && (x.Type != "run" || i.Target == x.Target)); }
        const int Dense = 24; // больше в одном ряду не помещается: значки налезают друг на друга
        public static void Insert(Item x, int to, int row)
        {
            var l = Items.Select(i => i.Copy()).ToList(); int slot = l.FindIndex(i => i.Type == "none"); if (slot < 0) throw new InvalidOperationException("В кольце больше нет места. Сначала перенесите одну кнопку вниз."); Item n = x.Copy(); n.Row = Levels(l) - 1; l[slot] = n; int from = Visible(l).IndexOf(n);
            // Shifted раскладывает кнопки по строкам заново, поэтому после вставки настройки перечитываются целиком.
            l = Shifted(l, from, to, row); if (Levels(l) == 1 && Visible(l).Count > Dense) Spread(l, 2); var was = Items; Items = l; try { Save(); } catch (Exception) { Items = was; throw; } var s = Swapped; if (s != null) s(-1, null);
        }
        public static void Remove(int at) { var v = Visible(Items); if (v.Count <= Fewest) throw new InvalidOperationException("В кольце должны остаться хотя бы три кнопки."); int slot = Items.IndexOf(v[at]); var l = Items.Select(i => i.Copy()).ToList(); l[slot] = new Item(l[slot].Glyph, "", "none", ""); Pack(l); Swap(slot, l); }
        public static void Move(int from, int to, int row) { var was = Items; Items = Shifted(Items, from, to, row); try { Save(); } catch (Exception) { Items = was; throw; } var m = Moved; if (m != null) m(from, to, row); }

        // Возвращает false, если файла настроек ещё нет (первый запуск).
        public static bool Load()
        {
            if (!File.Exists(FilePath)) return false;
            var list = Defaults(); var got = new HashSet<int>(); string[] rows = new string[0];
            foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
            {
                int e = line.IndexOf('=');
                if (e < 1) continue;
                string k = line.Substring(0, e).Trim(), v = line.Substring(e + 1);
                int n;
                if (k == "instant") Instant = v.Trim() == "1";
                else if (k == "size") { if (int.TryParse(v.Trim(), out n)) Size = Math.Max(Least, Math.Min(1, n / 100.0)); }
                else if (k == "rows") rows = v.Split(',');
                else if (k == "right") Right = v.Trim() != "0";
                else if (k == "wheel") Wheel = v.Trim() != "0";
                else if (k == "colors") Colors = Hue.Find(v.Trim()).Id;
                else if (k == "code") { string c = v.Trim(); if (c.Length > 3 && Path.IsPathRooted(c)) Code = c; }
                else if (k == "memory") { string d = v.Trim(); try { if (d.Length > 3 && Path.IsPathRooted(d)) MemoryStore.Dir = Path.GetFullPath(d); } catch (Exception) { } }
                else if (k == "keys") HotKeys.Text = v.Trim(); else if (k == "puck") PuckKeys.Text = v.Trim(); else if (k == "lean") Lean.Text = v.Trim();
                else if (k == "money") Money = v.Trim() != "0";
                else if (k == "ai") { if (v.Trim() == "grok" || v.Trim() == "claude") Ai = v.Trim(); }
                else if (k == "agree") Agree = v.Trim() == "2" ? 2 : v.Trim() == "1" ? 1 : 0;
                else if (k == "lines") { if (LineTypes.Any(t => t[0] == v.Trim())) Lines = v.Trim(); }
                else if (int.TryParse(k, out n) && n >= 1 && n <= Count)
                {
                    string[] p = v.Split(new[] { '|' }, 4);
                    int code;
                    if (p.Length == 4 && int.TryParse(p[0], NumberStyles.HexNumber, null, out code) && code > 0 && code < 0xD800 | code >= 0xE000 && code <= 0xFFFF
                        && Types.Any(t => t[0] == p[2]))
                    { list[n - 1] = new Item(((char)code).ToString(), p[1], p[2], p[3]); got.Add(n - 1); }
                }
            }
            // Секторов стало больше: новые встают в конец, если человек ещё не поставил такие сам.
            for (int i = 14; i < Count; i++) if (!got.Contains(i) && got.Any(j => list[j].Type == list[i].Type)) list[i] = new Item(list[i].Glyph, "", "none", "");
            // Настройки прежней версии: сектор «Заметки» открывал Блокнот, теперь у программы свои заметки.
            if (!File.ReadAllText(FilePath).Contains("\n9="))
                foreach (Item i in list) if (i.Type == "run" && i.Target == "notepad.exe") { i.Type = "notes"; i.Target = ""; }
            // Сектор «Буфер» убран, на его месте студия. Один раз: выбрать его снова можно в настройках.
            if (!File.ReadAllText(FilePath).Contains("\nstudio=1") && !list.Any(i => i.Type == "studio")) for (int i = 0; i < list.Count; i++) if (list[i].Type == "clip") { list[i] = new Item(Pics.Studio, "Студия", "studio", ""); break; }
            foreach (Item i in list) if (i.Type == "board" && i.Name == "Задачи") i.Name = "Таск трекер"; // так кнопка называлась в первый день
            foreach (Item i in list) if (i.Type == "text" && i.Glyph == "\uE8A5") i.Glyph = Pics.Text; // в первый день был листок без строчек
            foreach (Item i in list) if (i.Type == "studio" && i.Glyph == "\uE9E9") i.Glyph = Pics.Studio; // раньше у студии был обычный значок
            // Раньше фотоаппарат стоял у скриншота, а у фото была рамка. Меняем местами, если человек не выбирал значки сам.
            Item shot = list.FirstOrDefault(i => i.Type == "shot" && i.Glyph == "\uE722"), photo = list.FirstOrDefault(i => i.Type == "photo" && i.Glyph == "\uE8B8"); if (shot != null && photo != null) { shot.Glyph = "\uE8B8"; photo.Glyph = "\uE722"; }
            for (int i = 0, r; i < list.Count && i < rows.Length; i++) if (int.TryParse(rows[i].Trim(), out r)) list[i].Row = Math.Max(0, Math.Min(MostRows - 1, r)); Pack(list);
            // Плеер появился позже: один раз встаёт на свободное место кольца, в самый дальний ряд.
            if (!File.ReadAllText(FilePath).Contains("\nplayer=1") && !list.Any(i => i.Type == "player")) { int free = list.FindIndex(i => i.Type == "none"); if (free >= 0) list[free] = new Item("\uE768", "Плеер", "player", "") { Row = Levels(list) - 1 }; }
            if (Visible(list).Count >= 3) Items = list;
            return true;
        }
        public static void Save()
        {
            var sb = new StringBuilder("instant=" + (Instant ? "1" : "0") + "\r\nright=" + (Right ? "1" : "0") + "\r\nsize=" + Math.Round(Size * 100) + "\r\nstudio=1\r\nplayer=1\r\nrows=" + string.Join(",", Items.Select(i => i.Row)) + "\r\nwheel=" + (Wheel ? "1" : "0") + "\r\nlines=" + Lines + "\r\nmoney=" + (Money ? "1" : "0") + (Code.Length > 0 ? "\r\ncode=" + Code : "") + (MemoryStore.Custom ? "\r\nmemory=" + MemoryStore.Dir : "") + "\r\nkeys=" + HotKeys.Text + (PuckKeys.Text.Length > 0 ? "\r\npuck=" + PuckKeys.Text : "") + (Lean.Text.Length > 0 ? "\r\nlean=" + Lean.Text : "") + "\r\ncolors=" + Colors + "\r\nagree=" + Agree + "\r\nai=" + Ai + "\r\n");
            for (int i = 0; i < Items.Count; i++)
                sb.AppendFormat("{0}={1:X4}|{2}|{3}|{4}\r\n", i + 1, (int)Items[i].Glyph[0], Items[i].Name.Replace('|', '/'), Items[i].Type, Items[i].Target);
            File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
        }
        public static bool AutoStart
        {
            get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("NeoRing") != null; }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue("NeoRing", "\"" + Exe + "\"");
                    else k.DeleteValue("NeoRing", false);
                }
            }
        }
    }

    // Снимок области: «Ножницы» кладут картинку в буфер, а мы сразу открываем её в Paint.
    static class Shot
    {
        static DispatcherTimer wait;
        // done == null: сохранить и открыть в Paint. Иначе снимок получает тот, кто его заказал.
        public static void Take(Action<IDataObject> done = null) { App.Clear(delegate { Snip(done); }); }
        static void Snip(Action<IDataObject> done)
        {
            if (wait != null) wait.Stop(); // новый снимок отменяет прежнее ожидание
            uint seen = Native.GetClipboardSequenceNumber(); DateTime since = DateTime.Now; bool got = false;
            Actions.Start("ms-screenclip:", "");
            var t = wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            t.Tick += delegate
            {
                // Esc в «Ножницах» буфер не меняет: тогда просто перестаём ждать.
                if ((DateTime.Now - since).TotalSeconds > 60) { t.Stop(); return; }
                uint now = Native.GetClipboardSequenceNumber();
                if (now == seen && !got) return;
                try
                {
                    IDataObject d = Clipboard.GetDataObject();
                    if (d == null || !Has(d)) { seen = now; got = false; return; } // скопировали текст, а не снимок
                    if (!got) { got = true; return; } // ещё один тик: «Ножницы» могут сами сохранить файл
                    t.Stop();
                    if (done != null) done(d); else Edit(Saved(Folder(), since) ?? Save(d, Folder("NeoRing")));
                }
                catch (COMException) { } // буфер занят другой программой, повторим
                catch (Exception ex) { t.Stop(); App.Notify("Снимок не открылся", ex.Message + " Он остался в буфере обмена."); }
            };
            t.Start();
        }
        static string Folder(string name = "Screenshots") { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), name); }
        public static bool Has(IDataObject d) { return d.GetDataPresent("PNG") || d.GetDataPresent(DataFormats.Bitmap); }
        // Файл, который «Ножницы» только что сохранили сами, чтобы не делать вторую копию.
        static string Saved(string dir, DateTime since)
        {
            if (!Directory.Exists(dir)) return null;
            FileInfo f = new DirectoryInfo(dir).GetFiles("*.png").OrderByDescending(x => x.CreationTime).FirstOrDefault();
            return f != null && f.CreationTime >= since && f.Length > 0 ? f.FullName : null;
        }
        static string Save(IDataObject d, string dir)
        {
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "Снимок " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".png");
            Write(d, file); return file;
        }
        public static void Write(IDataObject d, string file)
        {
            var png = d.GetData("PNG") as Stream;
            BitmapSource b = png != null ? BitmapFrame.Create(png, BitmapCreateOptions.None, BitmapCacheOption.OnLoad) : (BitmapSource)d.GetData(DataFormats.Bitmap);
            // Без прозрачности: у картинок из буфера она часто заполнена нулями.
            var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0)));
            using (var s = File.Create(file)) e.Save(s);
        }
        static void Edit(string file)
        {
            try { Actions.Start("mspaint.exe", "\"" + file + "\""); }
            catch (System.ComponentModel.Win32Exception) { Actions.Start(file, ""); } // Paint удалён: программа для картинок по умолчанию
        }
    }

    static class Actions
    {
        public static void Run(Item i)
        {
            try
            {
                switch (i.Type)
                {
                    case "music": Native.Keys(0xB3); break;
                    case "next": Native.Keys(0xB0); break;
                    case "volume": Native.Keys(0xAD); break;
                    case "clip": Native.Keys(0x5B, 0x56); break;
                    case "desktop": Native.Keys(0x5B, 0x44); break;
                    case "lock": Native.LockWorkStation(); break;
                    case "shot": Shot.Take(); break;
                    case "browser": App.ShowBrowser(); break;
                    case "life": App.ShowLife(true); break;
                    case "notes": App.ShowLife(false); break;
                    case "guide": App.ShowGuide(); break;
                    case "memory": App.ShowMemory(); break;
                    case "server": App.ShowServer(); break;
                    case "photo": App.ShowCamera(); break;
                    case "webcam": App.ShowWebcam(); break;
                    case "remind": App.ShowReminders(null); break;
                    case "templates": App.ShowTemplates(); break;
                    case "claude": App.OpenSession(Kit.Claude, null, null); break;
                    case "grok": App.OpenSession(Kit.Grok, null, null); break;
                    case "cursor": App.OpenSession(Kit.Cursor, null, null); break;
                    case "money": App.ShowMoney(); break;
                    case "saver": App.ShowSaver(); break;
                    case "act": App.ShowAct(); break;
                    case "tuner": App.ShowTuner(); break;
                    case "piano": App.ShowPiano(); break;
                    case "studio": App.ShowStudio(); break;
                    case "crypto": App.ShowCrypto(); break;
                    case "feel": App.ShowFeel(); break;
                    case "meds": App.ShowMeds(); break;
                    case "board": App.ShowBoard(); break;
                    case "console": App.ShowConsole(); break;
                    case "games": App.ShowEngine(); break;
                    case "sounds": App.ShowSpeech(); break;
                    case "record": App.ShowRecord(); break;
                    case "text": App.ShowText(); break;
                    case "sessions": App.ShowSessions(); break;
                    case "change": App.ShowCode(); break;
                    case "settings": App.ShowSettings(); break;
                    case "tidy": App.ShowTidy(); break;
                    case "draw": App.ShowDraw(); break;
                    case "player": App.ShowPlayer(); break;
                    case "tennis": App.ShowTennis(); break;
                    case "glovo": App.ShowFood(); break;
                    case "widget": App.ShowWidget(); break;
                    case "map": App.ShowMap(); break;
                    case "voice": App.ShowVoice(); break;
                    case "run": Open(i.Target); break;
                }
            }
            catch (Exception ex) { App.Notify("Не получилось: " + i.Name, ex.Message); }
        }
        public static void Start(string file, string args)
        {
            if (!App.RingFixed) App.CloseRing(); // открывается чужая программа: NeoRing уходит с экрана
            // Без этого Windows откроет новое окно позади текущего.
            Native.Keys(0xE8);
            Native.AllowSetForegroundWindow(-1);
            var si = new ProcessStartInfo(file, args) { UseShellExecute = true };
            try { if (Path.IsPathRooted(file) && File.Exists(file)) si.WorkingDirectory = Path.GetDirectoryName(file); }
            catch (ArgumentException) { }
            using (Process.Start(si)) { }
        }
        // Программа, которая открывает сайты по умолчанию, или null.
        static string BrowserExe()
        {
            string exe = null;
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice"))
            {
                string id = k == null ? null : k.GetValue("ProgId") as string;
                if (id != null)
                    using (var c = Registry.ClassesRoot.OpenSubKey(id + @"\shell\open\command"))
                    {
                        string cmd = c == null ? null : c.GetValue(null) as string;
                        if (cmd != null && cmd.StartsWith("\"") && cmd.IndexOf('"', 1) > 1) exe = cmd.Substring(1, cmd.IndexOf('"', 1) - 1);
                    }
            }
            return exe != null && File.Exists(exe) ? exe : null;
        }
        // urls == null: просто открыть браузер. Иначе открыть все адреса вместе, по возможности в новом окне.
        public static void OpenBrowser(List<string> urls)
        {
            string exe = BrowserExe();
            if (urls == null) { if (exe != null) Start(exe, ""); else Start("https://www.google.com", ""); return; }
            string b = exe == null ? "" : Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
            if (new[] { "chrome", "msedge", "brave", "vivaldi", "opera", "browser", "chromium" }.Contains(b))
                Start(exe, "--new-window " + string.Join(" ", urls.Select(x => "\"" + x + "\"")));
            else foreach (string x in urls) Start(x, "");
        }
        public static void Open(string target)
        {
            string t = Environment.ExpandEnvironmentVariables(target.Trim());
            if (t.Length == 0) throw new Exception("В настройках не указано, что открывать.");
            if (t[0] == '"')
            {
                int e = t.IndexOf('"', 1);
                if (e > 0) { Start(t.Substring(1, e - 1), t.Substring(e + 1).Trim()); return; }
            }
            int s = t.IndexOf(' ');
            if (s < 0 || File.Exists(t) || Directory.Exists(t) || t.Contains("://")) Start(t, "");
            else Start(t.Substring(0, s), t.Substring(s + 1));
        }
    }

    // Рисует кольцо. Используется и в меню, и как предпросмотр в настройках.
    class Ring : FrameworkElement
    {
        public bool Awake, OnOwl; // Awake: совёнок на экране. OnOwl: курсор на его значке, он над булавкой
        public bool Locked, OnLock; public const double LockY = 32; // Locked: иконки вокруг кольца на замке. OnLock: курсор на замке
        public bool Hub, Fixed; // Hub: курсор в середине кольца. Fixed: кольцо закреплено
        public const double K = 1.25, Inner = 47 * K;
        // Ряды кольца: внутренний и внешний край каждого. Чем больше рядов, тем кольцо шире.
        static readonly double[][] Bands = { new double[] { 55, 110 }, new double[] { 51, 84, 87, 121 }, new double[] { 51, 82, 85, 116, 119, 150 } }; static readonly double[] Rims = { 130, 144, 171 };
        public static int Levels = 1; // сколько рядов у кольца на экране
        public static double Body { get { return Rims[Levels - 1] * K; } } public static double Outer { get { return Body + 70 * K; } } public static double More { get { return Body - 130 * K; } } // More: на сколько кольцо шире однорядного
        public int Rows { get { return Math.Min(Bands.Length, Config.Levels(Items)); } } double Own { get { return Rims[Rows - 1] * K; } }
        // Кнопок во внешнем ряду мало: они стоят дугой вокруг верха, а не растягиваются на весь круг. Внутренний ряд замкнут всегда.
        static bool Whole(int n, int rows, int row) { return rows == 1 || n >= 8 || row == 0 && n > 2; }
        static double Step(int n, int rows, int row) { return Math.PI * 2 / (Whole(n, rows, row) ? n : 8); }
        static double Angle(int i, int n, int rows, int row) { return -Math.PI / 2 + (Whole(n, rows, row) ? i : i - (n - 1) / 2.0) * Step(n, rows, row); }
        // Место в ряду из n кнопок. near: ближайшее, иначе -1 там, где кнопки нет.
        static int Slot(double angle, int n, int rows, int row, bool near)
        {
            double step = Step(n, rows, row), t = (angle - Angle(0, n, rows, row)) / step, turn = Math.PI * 2 / step; if (Whole(n, rows, row)) return ((int)Math.Round(t) % n + n) % n;
            t -= Math.Floor((t - (n - 1) / 2.0) / turn + .5) * turn; int i = (int)Math.Round(t); return i >= 0 && i < n ? i : near ? Math.Max(0, Math.Min(n - 1, i)) : -1;
        }
        int Band(double r, int rows, int now) { double[] b = Bands[rows - 1]; for (int i = 0; i < rows - 1; i++) { double edge = (b[i * 2 + 1] + b[i * 2 + 2]) / 2 + (now < 0 ? 0 : now <= i ? 2 : -2); if (r / K < edge) return i; } return rows - 1; }
        // Какая кнопка под точкой (от середины кольца). На границе рядов выбор держится за прежний ряд, чтобы не прыгал.
        public int Find(double x, double y)
        {
            int rows = Rows, row = Band(Math.Sqrt(x * x + y * y), rows, Sel >= 0 && Sel < Items.Count ? Items[Sel].Row : -1), n = Items.Count(i => i.Row == row); if (n == 0) return -1;
            int at = Slot(Math.Atan2(y, x), n, rows, row, false); return at < 0 ? -1 : Items.Count(i => i.Row < row) + at;
        }
        // Кнопку несут: куда она встанет. Потянули за внешний край: появляется новый ряд.
        public int Bring(int held, double x, double y)
        {
            Item it = Items[held]; int rows = Rows; double r = Math.Sqrt(x * x + y * y), rim = Bands[rows - 1][rows * 2 - 1]; if (r < Inner) return held; int row = Band(r, rows, it.Row); if (r / K > rim + 10 && rows < Config.MostRows && Items.Count > 3 && Items.Count(i => i.Row == it.Row) > 1) row = rows;
            var rest = Items.Where(i => i != it).ToList(); it.Row = row; Items = rest; int n = rest.Count(i => i.Row == row) + 1; Items.Insert(rest.Count(i => i.Row < row) + Slot(Math.Atan2(y, x), n, Math.Max(rows, row + 1), row, true), it); Config.Pack(Items); return Items.IndexOf(it);
        }
        public Scheme Look; // своя гамма: в настройках кольцо показывает выбранную, пока её не сохранили; null — гамма всей программы
        Color C(byte r, byte g, byte b) { return Look == null ? Hue.Rgb(r, g, b) : Hue.Turn(Look, Color.FromRgb(r, g, b)); }
        Color Cy { get { return C(0x22, 0xE6, 0xFF); } }
        Color Mg { get { return C(0xFF, 0x3D, 0xA8); } }
        // Свой цвет кнопки: тот же, что у её круга под кольцом (Browser.cs), чтобы после переноса она светилась так же.
        Color Tint(string type) { return type == "act" ? C(0xFF, 0xB0, 0x3D) : type == "sessions" || type == "games" ? C(0xA9, 0x7B, 0xFF) : Cy; }
        static readonly Typeface Icons = new Typeface(new FontFamily("Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        static readonly Typeface Txt = new Typeface(new FontFamily("Bahnschrift, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        static readonly Stopwatch Clock = Stopwatch.StartNew();

        public List<Item> Items = new List<Item>();
        public int Sel = -1; public bool Lifted; // выбранную кнопку держат и переносят
        public string[] Say; // название и подсказка кнопки под курсором, если это не сектор
        // Кольцо, подпись, ползунок и всё вокруг уменьшаются вместе.
        double zoom = 1; public double Zoom { get { return zoom; } set { if (zoom == value) return; zoom = value; RenderTransformOrigin = new Point(.5, .5); RenderTransform = new ScaleTransform(value, value); InvalidateVisual(); } }
        public void Fit(double half) { Zoom = Math.Min(1, half / (Own + 12)); } // образец в настройках не шире своего места
        public int Panel; // 1 снизу, -1 сверху, 0 нет
        public bool Still = !SystemParameters.ClientAreaAnimation;
        double[] heat = new double[Config.Count], dim = new double[Config.MostRows];
        double t0, closeT = -1;
        Action closed;
        bool running;

        public void Open() { Load1.Begin(); t0 = Clock.Elapsed.TotalSeconds; closeT = -1; closed = null; Array.Clear(heat, 0, heat.Length); Array.Clear(dim, 0, dim.Length); Animate(true); }
        public void Close(Action done) { closeT = Clock.Elapsed.TotalSeconds; closed = done; Animate(true); }
        // Кольцо может стоять на экране часами. Пока мышь в стороне и ничего не меняется, оно вращается дальше, но рисуется реже, чтобы меньше занимать процессор.
        public bool Calm; string shown; double till, last, spin, step1 = 1; public bool Moving { get { return running; } } // spin: угол украшений; step1: сколько обычных кадров прошло с прошлого рисования
        // Сколько кольцо открыто на этот раз. Открыли заново: счёт с нуля.
        long Second { get { return (long)Math.Max(0, Clock.Elapsed.TotalSeconds - t0); } } long drawn = -1;
        public string Session { get { long s = Second; return (s / 3600).ToString("00") + ":" + (s / 60 % 60).ToString("00") + ":" + (s % 60).ToString("00"); } }
        public void Beat()
        {
            double now = Clock.Elapsed.TotalSeconds; string s = Sel + "|" + (Say == null ? "" : string.Join("|", Say)) + "|" + Panel + Lifted + Dial + Muted + Tried + Fixed + Hub + Locked + OnLock + Awake + OnOwl + Level + DateTime.Now.ToString("HH:mm") + string.Join("", Items.Select(i => i.Glyph + i.Name));
            if (!Calm || closeT >= 0 || now - t0 < .7 || s != shown) till = now + .7; shown = s; if (now < till) Animate(true); else if (!Still) { Animate(false); if (!lull.IsEnabled) lull.Start(); } else { Animate(false); if (now - last > 1 || Second != drawn) { drawn = Second; InvalidateVisual(); } }
        }
        readonly DispatcherTimer lull = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
        // Вращающиеся дуги лежат отдельным слоем: пока кольцо в покое, поворачиваются только они, а остальное не перерисовывается.
        readonly DrawingVisual deco = new DrawingVisual(), wide = new DrawingVisual(), marks = new DrawingVisual(), core = new DrawingVisual(); readonly RotateTransform wideTurn = new RotateTransform(), marksTurn = new RotateTransform(), coreTurn = new RotateTransform();
        protected override int VisualChildrenCount { get { return 1; } } protected override Visual GetVisualChild(int i) { return deco; }
        public Ring()
        {
            wide.Transform = wideTurn; marks.Transform = marksTurn; core.Transform = coreTurn; foreach (var v in new[] { wide, marks, core }) deco.Children.Add(v); AddVisualChild(deco);
            lull.Tick += delegate { if (!IsVisible) { lull.Stop(); return; } double now = Clock.Elapsed.TotalSeconds; if (Second != drawn) { drawn = Second; InvalidateVisual(); return; } if (now - last < 1) spin += now - last; last = now; Turn(spin); };
        }
        void Turn(double t) { double g = 180 / Math.PI; wideTurn.Angle = t * .8 * g % 360; marksTurn.Angle = -t * .1 * g % 360; coreTurn.Angle = -t * 1.6 * g % 360; }
        void Deco(Transform at, double alpha, double t)
        {
            deco.Transform = at; deco.Opacity = alpha; Turn(t); double rim = Own / K - 130;
            using (var d = wide.RenderOpen()) for (int j = 0; j < 3; j++) { double b = j * Math.PI * 2 / 3; Glow(d, Arc(126 + rim, b, b + .9), j == 1 ? Mg : Cy, 2, 1); }
            using (var d = marks.RenderOpen()) for (int j = 0; j < 72; j++) { double b = j * Math.PI / 36; d.DrawLine(P(Cy, j % 6 == 0 ? .7 : .25, 1), At(120 + rim, b), At((j % 6 == 0 ? 115.5 : 118) + rim, b)); }
            using (var d = core.RenderOpen()) Glow(d, Arc(47, 0, 4), Mg, 1.8, 1);
        }
        public void Animate(bool on)
        {
            if (on) lull.Stop();
            if (on == running) return;
            running = on;
            if (on) CompositionTarget.Rendering += Tick; else CompositionTarget.Rendering -= Tick;
        }
        void Tick(object s, EventArgs e)
        {
            double at = Clock.Elapsed.TotalSeconds; if (closeT >= 0 || at - t0 < .7 || at - last > .025) InvalidateVisual();
            if (closeT >= 0 && Clock.Elapsed.TotalSeconds - closeT > .2)
            {
                Animate(false);
                Action a = closed; closed = null;
                if (a != null) a();
            }
        }

        static Brush B(Color c, double a) { var b = new SolidColorBrush(Color.FromArgb((byte)(Math.Max(0, Math.Min(1, a)) * 255), c.R, c.G, c.B)); b.Freeze(); return b; }
        static Pen P(Color c, double a, double w) { var p = new Pen(B(c, a), w); p.Freeze(); return p; }
        static Point At(double r, double a) { return new Point(Math.Cos(a) * r, Math.Sin(a) * r); }
        // Неоновое свечение: несколько широких прозрачных обводок под чёткой линией.
        static void Glow(DrawingContext d, Geometry g, Color c, double w, double power)
        {
            d.DrawGeometry(null, P(c, .07 * power, w + 13), g);
            d.DrawGeometry(null, P(c, .13 * power, w + 7), g);
            d.DrawGeometry(null, P(c, .26 * power, w + 3), g);
            d.DrawGeometry(null, P(c, 1, w), g);
        }
        static Geometry Arc(double r, double a, double b)
        {
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(At(r, a), false, false); c.ArcTo(At(r, b), new Size(r, r), 0, b - a > Math.PI, SweepDirection.Clockwise, true, false); }
            g.Freeze(); return g;
        }
        static Geometry Sector(double r1, double r2, double a, double b, double gap)
        {
            var g = new StreamGeometry();
            double g1 = gap / r1, g2 = gap / r2; bool big = b - a > Math.PI;
            using (var c = g.Open())
            {
                c.BeginFigure(At(r2, a + g2), true, true);
                c.ArcTo(At(r2, b - g2), new Size(r2, r2), 0, big, SweepDirection.Clockwise, true, false);
                c.LineTo(At(r1, b - g1), true, false);
                c.ArcTo(At(r1, a + g1), new Size(r1, r1), 0, big, SweepDirection.Counterclockwise, true, false);
            }
            g.Freeze(); return g;
        }
        FormattedText F(string s, Typeface f, double size, Brush b, double max)
        {
            var t = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, f, size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            if (max > 0) { t.MaxTextWidth = max; t.MaxLineCount = 1; t.Trimming = TextTrimming.CharacterEllipsis; }
            return t;
        }

        protected override void OnRender(DrawingContext d)
        {
            int n = Items.Count;
            if (n < 1) return;
            double now = Clock.Elapsed.TotalSeconds, fresh = now - last, t; last = now; step1 = Math.Min(6, fresh * 60); if (!Still && fresh < 1) spin += fresh; t = Still ? 2 : spin;
            double q = Still ? 1 : Math.Min(1, (now - t0) / .42);
            double p = Still ? 1 : Math.Max(0, 1 + 2.4 * Math.Pow(q - 1, 3) + 1.4 * Math.Pow(q - 1, 2));
            double alpha = q;
            if (closeT >= 0)
            {
                double z = Math.Min(1, (now - closeT) / .16);
                alpha *= 1 - z; p *= 1 + z * .12;
            }
            var set = new TransformGroup(); set.Children.Add(new RotateTransform((1 - p) * -40)); set.Children.Add(new ScaleTransform(K * p, K * p)); set.Children.Add(new TranslateTransform(ActualWidth / 2, ActualHeight / 2)); Deco(set, Math.Max(0, alpha), t);
            if (alpha <= 0) return;
            d.PushTransform(new TranslateTransform(ActualWidth / 2, ActualHeight / 2));
            d.PushOpacity(alpha);
            if (Panel != 0) DrawPanel(d, q);

            d.PushTransform(new ScaleTransform(K * p, K * p));
            d.PushTransform(new RotateTransform((1 - p) * -40));
            int rows = Rows; var many = new int[rows]; var first = new int[rows]; foreach (Item x in Items) many[x.Row]++; for (int r = 1; r < rows; r++) first[r] = first[r - 1] + many[r - 1]; int live = Sel >= 0 && Sel < n ? Items[Sel].Row : -1;
            for (int r = 0; r < rows; r++) dim[r] += ((live >= 0 && live != r ? .45 : 0) - dim[r]) * (Still ? 1 : 1 - Math.Pow(.8, step1)); // пока выбран один ряд, другие приглушены
            for (int pass = 0; pass < 3; pass++) // цветные кнопки, а потом выбранный сектор рисуем поверх соседей
                for (int i = 0; i < n; i++)
                {
                    if ((i == Sel ? 2 : Tint(Items[i].Type) != Cy ? 1 : 0) != pass) continue;
                    heat[i] += ((i == Sel ? 1 : 0) - heat[i]) * (Still ? 1 : 1 - Math.Pow(.76, step1));
                    int row = Items[i].Row; double step = Step(many[row], rows, row), h = heat[i], a = Angle(i - first[row], many[row], rows, row), r1 = Bands[rows - 1][row * 2], r2 = Bands[rows - 1][row * 2 + 1], pop = rows == 1 ? 9 : row == rows - 1 ? 6 : 2, size = rows == 1 ? 1 : Math.Min(.86, step * (r1 + r2) / 2 / 27);
                    Color own = Tint(Items[i].Type), c = h > .5 ? Mg : own;
                    double up = Lifted && i == Sel ? pop : 0; Geometry g = Sector(r1 + up * .6, r2 + h * pop + up, a - step / 2, a + step / 2, rows == 1 ? 2.2 : 1.5); d.PushOpacity(1 - dim[row]);
                    bool lit = own != Cy; // цветная кнопка светится так же, как под кольцом: тёплая заливка, мягкое сияние и белый значок
                    d.DrawGeometry(lit ? B(C((byte)(own.R * .2), (byte)(own.G * .2), (byte)(own.B * .2)), .94) : B(C(9, 13, 24), .86), null, g);
                    d.DrawGeometry(B(c, lit ? h * .32 : .07 + h * .25), null, g);
                    if (lit) d.DrawGeometry(null, P(c, .2 + h * .15, 9), g);
                    Glow(d, g, c, lit ? 2 : 1.2 + h * .8, lit ? 1.3 + h * .5 : .6 + h);
                    Point o = At((r1 + r2) / 2 - (rows == 1 ? .5 : 0) + h * pop * .45 + up, a);
                    Geometry pic = Pics.Get(Items[i].Glyph); Brush ink = h > .5 || lit ? Brushes.White : B(own, 1);
                    var ic = pic != null ? null : F(Items[i].Glyph, Icons, (22 + h * 5) * size, ink, 0);
                    d.PushTransform(new TranslateTransform(o.X, o.Y));
                    d.PushTransform(new RotateTransform((1 - p) * 40));
                    if (pic == null) d.DrawText(ic, new Point(-ic.Width / 2, -ic.Height / 2));
                    else { double z = (24 + h * 5) / 24 * size; d.PushTransform(new ScaleTransform(z, z)); d.PushTransform(new TranslateTransform(-12, -12)); d.DrawGeometry(null, new Pen(ink, 1.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, pic); d.Pop(); d.Pop(); }
                    d.Pop(); d.Pop(); d.Pop();
                }
            d.DrawEllipse(B(C(9, 13, 24), .45), null, new Point(), 48, 48);
            if (Panel != 0)
            {
                // Кнопка в середине: закреплённое кольцо не уходит от щелчков мимо него.
                // Замок под кнопкой закрепления: иконки вокруг кольца остаются на своих местах.
                if (Awake || OnOwl) d.DrawEllipse(B(Awake ? Mg : Cy, OnOwl ? .4 : .2), null, new Point(0, -LockY), 11, 11);
                d.PushTransform(new TranslateTransform(-12 * .68, -LockY - 11.6 * .68)); d.PushTransform(new ScaleTransform(.68, .68)); d.DrawGeometry(null, new Pen(Awake || OnOwl ? Brushes.White : B(Cy, .75), 1.7) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Owl.Mark); d.Pop(); d.Pop();
                if (Locked || OnLock) d.DrawEllipse(B(Locked ? Mg : Cy, OnLock ? .4 : .2), null, new Point(0, LockY), 11, 11);
                var bolt = F(Locked ? "\uE72E" : "\uE785", Icons, 11, Locked || OnLock ? Brushes.White : B(Cy, .6), 0); d.DrawText(bolt, new Point(-bolt.Width / 2, LockY - bolt.Height / 2));
                if (Fixed) { d.DrawEllipse(B(Mg, Hub ? .4 : .26), null, new Point(), 20, 20); var o = new EllipseGeometry(new Point(), 20, 20); o.Freeze(); Glow(d, o, Mg, 1.4, 1); }
                else if (Hub) d.DrawEllipse(B(Cy, .16), null, new Point(), 20, 20);
                var pin = F(Fixed ? "\uE840" : "\uE718", Icons, 17, Fixed || Hub ? Brushes.White : B(Cy, .6), 0); d.DrawText(pin, new Point(-pin.Width / 2, -pin.Height / 2));
            }
            if (live >= 0) { double step = Step(many[live], rows, live), a = Angle(Sel - first[live], many[live], rows, live); Glow(d, Arc(40, a - step / 2.4, a + step / 2.4), Cy, 3, 1); }
            d.Pop(); d.Pop(); d.Pop(); d.Pop();
        }

        // ---- ползунок громкости: занимает место нео-окна ----
        public bool Dial, Muted, Tried; public double Level; // Tried: громкость уже крутили, подсказка не нужна
        double level = -1; // level: то, что нарисовано, плавно догоняет Level
        public const double From = -101, To = 87; // края ползунка
        public Rect Board { get { return new Rect(-165, Panel > 0 ? Own + 22 : -Own - 86, 330, 64); } }
        void DrawDial(DrawingContext d, double x, double y)
        {
            level = level < 0 || Still ? Level : level + (Level - level) * (1 - Math.Pow(.7, step1)); Color c = Muted ? C(0xA9, 0xC4, 0xD6) : Cy; double at = From + (To - From) * level, m = y + (Tried && !Muted ? 32 : 26);
            var ic = F(Muted ? "\uE74F" : "\uE767", Icons, 24, Muted ? B(Mg, 1) : Brushes.White, 0); d.DrawText(ic, new Point(x + 32 - ic.Width / 2, y + 32 - ic.Height / 2));
            d.DrawLine(P(Cy, .22, 6), new Point(From, m), new Point(To, m));
            if (at > From + .5) { var fill = new LineGeometry(new Point(From, m), new Point(at, m)); fill.Freeze(); Glow(d, fill, c, 4, Muted ? .4 : 1.1); }
            d.DrawEllipse(B(Muted ? c : Mg, .18), null, new Point(at, m), 15, 15); d.DrawEllipse(B(Muted ? c : Mg, .4), null, new Point(at, m), 11, 11); d.DrawEllipse(Brushes.White, P(Muted ? c : Mg, 1, 2.5), new Point(at, m), 7, 7);
            var pc = F(Math.Round(Level * 100) + "%", Txt, 20, B(c, 1), 0); d.DrawText(pc, new Point(x + 316 - pc.Width, y + 32 - pc.Height / 2));
            if (Muted || !Tried) d.DrawText(F(Muted ? "Звук выключен" : "Крутите колёсико", Txt, 12, B(C(0xA9, 0xC4, 0xD6), 1), 190), new Point(From, y + 42));
        }

        // Нео-окно с названием пункта, подсказкой и часами.
        static readonly string Version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        void DrawPanel(DrawingContext d, double q)
        {
            double w = 330 * Math.Min(1, q * 1.4), h = 64, x = -w / 2, cut = 14;
            if (w < 60) return;
            // Длинные подписи переносятся на новую строку, и окошко становится выше.
            bool on = Sel >= 0 && Sel < Items.Count, three = Say != null && Say.Length > 2, words = q >= .75 && !three && !(Dial && Say == null); FormattedText ct = F(DateTime.Now.ToString("HH:mm"), Txt, 18, B(Cy, 1), 0), head = null, foot = null;
            int busy = Say == null ? Load1.Percent : -1, full = Say == null ? Load1.Memory : -1; Func<string, int, FormattedText> much = (s, n) => F(s + (n < 0 ? "…" : n + "%"), Txt, 12, B(n > 85 ? Mg : C(0xA9, 0xC4, 0xD6), 1), 0); FormattedText cpu = much("ЦПУ ", busy), ram = much("ОЗУ ", full); double side = Math.Max(ct.Width, F("ЦПУ 100%", Txt, 12, Brushes.White, 0).Width); // место под «100%» всегда одно, чтобы надписи не прыгали
            double room = Say != null ? w - 44 : w - side - 74; // длинной надписи отдаём и место часов
            if (words)
            {
                head = F(Say != null ? Say[0] : on && Items[Sel].Name.Length > 0 ? Items[Sel].Name : "NeoRing", Txt, 18, Brushes.White, room); foot = F(Say != null ? Say[1] : on ? Config.Hint(Items[Sel]) : "В кольце: " + Session + "\nПамять NeoRing: " + Load1.OwnText, Txt, 12, B(C(0xA9, 0xC4, 0xD6), 1), room);
                head.MaxLineCount = 2; foot.MaxLineCount = head.Height > 30 ? 2 : 3; h = Math.Max(h, head.Height + foot.Height + 24);
            }
            double y = Panel > 0 ? Own + 22 : -Own - 22 - h;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(x + cut, y), true, true);
                c.PolyLineTo(new[] { new Point(x + w, y), new Point(x + w, y + h - cut), new Point(x + w - cut, y + h), new Point(x, y + h), new Point(x, y + cut) }, true, false);
            }
            g.Freeze();
            d.DrawGeometry(B(C(9, 13, 24), .92), null, g);
            Glow(d, g, Cy, 1.2, .8);
            if (q < .75) return;
            if (Dial && Say == null) { DrawDial(d, x, y); return; } level = -1;
            if (Say == null) { double ty = y + (h - ct.Height - cpu.Height - ram.Height) / 2; d.DrawText(ct, new Point(x + w - 18 - ct.Width, ty)); d.DrawText(cpu, new Point(x + w - 18 - cpu.Width, ty + ct.Height)); d.DrawText(ram, new Point(x + w - 18 - ram.Width, ty + ct.Height + cpu.Height)); }
            if (Say == null) d.DrawLine(P(Cy, .35, 1), new Point(x + w - 32 - side, y + 14), new Point(x + w - 32 - side, y + h - 14));
            d.DrawRectangle(B(Mg, 1), null, new Rect(x + 16, y + 16, 3, h - 32));
            if (three) { d.DrawText(F(Say[0], Txt, 18, Brushes.White, room), new Point(x + 28, y + 5)); d.DrawText(F(Say[1], Txt, 12, B(C(0xD8, 0xF6, 0xFF), 1), room), new Point(x + 28, y + 27)); d.DrawText(F(Say[2], Txt, 12, B(C(0xA9, 0xC4, 0xD6), 1), room), new Point(x + 28, y + 43)); return; }
            double top = y + (h - head.Height - foot.Height - 3) / 2; d.DrawText(head, new Point(x + 28, top)); if (Say == null && !on) { var v = F(Version, Txt, 13, B(C(0xA9, 0xC4, 0xD6), 1), 0); d.DrawText(v, new Point(x + w - 42 - side - v.Width, top + head.Baseline - v.Baseline)); } d.DrawText(foot, new Point(x + 28, top + head.Height + 3));
        }
    }

    class Overlay : Window
    {
        const int W = 560; static int H { get { return 640 + (int)(Ring.More * 2); } } // с запасом: пока кнопку несут, ряд может добавиться
        readonly Ring ring = new Ring();
        readonly DispatcherTimer track = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) }; // не ниже рисования: иначе при анимации наведение опаздывает
        readonly Orbit orbit;
        IntPtr hwnd; Native.POINT center, start; double dpi = 1, scale = 1; // dpi: масштаб экрана, scale: он же вместе с размером кольца
        bool armed; // курсор уже сдвинули, значит выбор осознанный
        public volatile bool IsOpen;

        public Overlay()
        {
            Title = "NeoRing"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize; IsHitTestVisible = false; Focusable = false;
            WindowStartupLocation = WindowStartupLocation.Manual; Width = W; Height = H; Content = ring;
            hwnd = new WindowInteropHelper(this).EnsureHandle();
            // не перехватывать клики, не брать фокус, не показывать в Alt+Tab
            Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x20 | 0x80 | 0x08000000);
            HwndSource.FromHwnd(hwnd).AddHook(delegate(IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled)
            {
                if (m == 0x0312) { if (HotKeys.Mine(w.ToInt32())) Toggle(); else Leave(null); handled = true; }
                return IntPtr.Zero;
            });
            track.Tick += delegate { if (visit != null) return; if (held >= 0) { Native.POINT k; Native.GetCursorPos(out k); if (Carry(k)) return; } if (haul) { Native.POINT h; Native.GetCursorPos(out h); Haul(h); return; } if (drag) { Native.POINT c; Native.GetCursorPos(out c); Slide(c); } mates = NeoWindow.Boxes(); if (mates.Length > 0) pinned = true; orbit.Avoid(mates); UpdateSel(); if (Fixed) Key(); ring.Calm = ring.Sel < 0 && ring.Say == null && !ring.Hub && !ring.OnLock && !ring.OnOwl && !dial; ring.Beat(); var pace = TimeSpan.FromMilliseconds(ring.Moving ? 15 : 60); if (track.Interval != pace) track.Interval = pace; }; // окно могло открыться и само, не от кольца
            orbit = new Orbit(this);
        }
        public IntPtr Handle { get { return hwnd; } }
        // Своя клавиша или кнопка мыши: первое нажатие открывает кольцо у курсора, второе убирает.
        public void Toggle() { if (IsOpen) { Leave(null); return; } Native.POINT p; Native.GetCursorPos(out p); OpenAt(p); }
        public void Raise() { Native.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x13); }
        void Place() { Height = H; Native.SetWindowPos(hwnd, new IntPtr(-1), center.X - (int)(W * dpi / 2), center.Y - (int)(H * dpi / 2), (int)(W * dpi), (int)(H * dpi), 0x10); }

        public void OpenAt(Native.POINT p)
        {
            if (IsOpen) { if (Fixed) Call(p); return; }
            Seen.Remember(); // какое окно было открыто: пригодится сектору «Что дальше?»
            IntPtr mon = Native.MonitorFromPoint(p, 2);
            var mi = new Native.MONITORINFO(); mi.size = Marshal.SizeOf(mi);
            Native.GetMonitorInfo(mon, ref mi);
            uint dx, dy;
            dpi = Native.GetDpiForMonitor(mon, 0, out dx, out dy) == 0 ? dx / 96.0 : 1; Sized();
            Ring.Levels = Config.Levels(Config.Items);
            // У края экрана сдвигаем внутрь только меню. Курсор остаётся на месте и ничего не выбирает, пока его не сдвинут.
            int m = (int)((Ring.Body + 8) * scale);
            center.X = Math.Max(mi.mon.L + m, Math.Min(mi.mon.R - m, p.X));
            center.Y = Math.Max(mi.mon.T + m, Math.Min(mi.mon.B - m, p.Y));
            armed = center.X == p.X && center.Y == p.Y; Native.GetCursorPos(out start); cameAt = Environment.TickCount;
            ring.Panel = center.Y + (Ring.Body + 95) * scale < mi.work.B ? 1 : -1;
            ring.Items = Shown();
            held = -1; ring.Lifted = false; ring.Sel = -1; ring.Say = null; spun = -1; notch = 0; dial = drag = haul = byHand = ring.Dial = false;
            ring.Open();
            IsOpen = true; RingTime.Start(delegate { return IsOpen && !(Fixed && busy); });
            Place(); Show(); Place();
            Fixed = ring.Fixed = busy = keyed = false; Key();
            track.Start();
            int side = ring.Panel; Native.RECT work = mi.work;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { if (IsOpen) orbit.ShowAround(center, scale, work, side); }));
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { if (IsOpen && NeoWindow.Any) Beside(delegate { NeoWindow.Return(false); }, false); }));
        }
        // Заметки и настройки открываются сбоку, а кольцо остаётся на месте. Щелчки по этим окнам проходят мимо кольца.
        volatile bool pinned; volatile Native.RECT[] mates = new Native.RECT[0];
        static readonly uint Me = (uint)Process.GetCurrentProcess().Id;
        // Эти кнопки открывают окна NeoRing. «Что дальше?» здесь нет: она подсказывает по чужой программе, и кольцо бы ей мешало.
        static readonly HashSet<string> Sides = new HashSet<string> { "player", "tennis", "glovo", "widget", "games", "sounds", "notes", "life", "server", "browser", "memory", "photo", "webcam", "remind", "templates", "claude", "grok", "cursor", "money", "saver", "act", "tuner", "piano", "studio", "crypto", "feel", "meds", "board", "map", "voice", "console", "record", "text", "draw", "sessions", "change", "settings", "tidy" };
        // При этих действиях закреплённое кольцо остаётся. Скриншоту и подсказке по окну оно мешало бы.
        static readonly HashSet<string> Calm = new HashSet<string> { "music", "next", "clip", "desktop", "run" };
        public static bool IsSide(string type) { return Sides.Contains(type); }
        void Side(Native.RECT work) { double more = Ring.More; int half = (int)((166 + more) * scale); NeoWindow.Ring = new Native.RECT { L = center.X - half, T = work.T, R = center.X + half, B = work.B }; NeoWindow.Core = new Native.RECT { L = center.X - half, T = Math.Max(work.T, center.Y - (int)(((ring.Panel < 0 ? 325 : 166) + more) * scale)), R = center.X + half, B = Math.Min(work.B, center.Y + (int)(((ring.Panel < 0 ? 166 : 325) + more) * scale)) }; NeoWindow.Room = Math.Max(center.X - half - work.L, work.R - center.X - half) / dpi; }
        // Окну не хватает места ни с одной стороны: кольцо отодвигается к ближнему краю.
        void Yield()
        {
            double need = NeoWindow.Wants(!byHand); if (!IsOpen || need <= NeoWindow.Room) return;
            var mi = new Native.MONITORINFO(); mi.size = Marshal.SizeOf(mi); Native.GetMonitorInfo(Native.MonitorFromPoint(center, 2), ref mi);
            int m = (int)((Ring.Body + 8) * scale), way = (int)Math.Ceiling(need * dpi + (166 + Ring.More) * scale) + 1, was = center.X;
            center.X = center.X * 2 >= mi.work.L + mi.work.R ? Math.Max(was, Math.Min(mi.mon.R - m, mi.work.L + way)) : Math.Min(was, Math.Max(mi.mon.L + m, mi.work.R - way));
            if (center.X == was) return; Side(mi.work); Place(); orbit.ShowAround(center, scale, mi.work, ring.Panel); NeoWindow.Rearrange();
        }
        // ---- закреплённое кольцо ----
        // Щелчок в середине закрепляет кольцо: щелчки, колёсико и правая кнопка мимо него достаются программам, а оно остаётся на экране.
        public volatile bool Fixed; volatile bool busy; bool keyed; // busy: человек ушёл работать в другую программу, и Esc принадлежит ей
        void Pin(bool on) { Fixed = ring.Fixed = on; busy = false; Key(); }
        void Key()
        {
            if (busy) { uint pid; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid); if (pid == Me || Web.Ours(pid)) busy = false; }
            bool want = IsOpen && !busy; if (want == keyed) return; keyed = want; if (want) Native.RegisterHotKey(hwnd, 1, 0x4000, 0x1B); else Native.UnregisterHotKey(hwnd, 1);
        }
        // Вызывается из потока мыши: щелчок мимо закреплённого кольца.
        public bool Outside(Native.POINT p) { if (!Fixed) return false; Point o = Local(p); return Math.Sqrt(o.X * o.X + o.Y * o.Y) > Ring.Body && !(ring.Dial && OnBoard(p)); }
        public void Away() { busy = true; }
        // Закреплённое кольцо позвали в другом месте: оно переезжает туда.
        void Call(Native.POINT p)
        {
            took = p; from = p; moved = byHand = armed = true; dial = ring.Dial = false; busy = false; orbit.Leave(); Haul(p); Settle();
        }
        // Кольцо берут левой кнопкой за середину и несут куда удобно. Круги и кнопки вокруг на это время гаснут и собираются на новом месте.
        volatile bool haul; bool moved, byHand, sized; Native.POINT took, from; // byHand: место выбрал человек, ради удобной ширины окна кольцо с него не уходит
        // Пока кольцо несут, колёсико меняет его размер. Когда отпустили, размер запоминается.
        public bool Hauling { get { return haul; } }
        public bool Lugging { get { return orbit != null && orbit.Dragging; } } // несут круг рабочей области или сервера
        void Sized() { scale = dpi * Config.Size; ring.Zoom = Config.Size; }
        void Resize(int delta, Native.POINT p)
        {
            Config.Size = Math.Max(Config.Least, Math.Min(1, Config.Size + delta / 120.0 * .05)); sized = true; if (!moved) { moved = byHand = armed = true; dial = ring.Dial = false; orbit.Leave(); } Sized(); Haul(p);
        }
        void Keep() { if (!sized) return; sized = false; Config.Size = Math.Round(Config.Size, 2); Sized(); try { Config.Save(); } catch (Exception ex) { App.Notify("Размер кольца не сохранился", ex.Message); } }
        void Haul(Native.POINT p)
        {
            if (!IsOpen) { haul = false; return; }
            if (!moved) { if (Math.Abs(p.X - took.X) + Math.Abs(p.Y - took.Y) <= 8 * scale) return; moved = byHand = armed = true; dial = ring.Dial = false; if (RingLock.On) orbit.Lift(); else orbit.Leave(); }
            IntPtr mon = Native.MonitorFromPoint(p, 2); var mi = new Native.MONITORINFO(); mi.size = Marshal.SizeOf(mi); Native.GetMonitorInfo(mon, ref mi);
            uint dx, dy; if (Native.GetDpiForMonitor(mon, 0, out dx, out dy) == 0) dpi = dx / 96.0; Sized(); int m = (int)((Ring.Body + 8) * scale);
            center.X = Math.Max(mi.mon.L + m, Math.Min(mi.mon.R - m, from.X + p.X - took.X)); center.Y = Math.Max(mi.mon.T + m, Math.Min(mi.mon.B - m, from.Y + p.Y - took.Y));
            ring.Sel = spun = -1; ring.Say = new[] { "Размер: " + Math.Round(Config.Size * 100) + "%", "Крутите колёсико: меньше или больше" }; ring.Panel = center.Y + (Ring.Body + 95) * scale < mi.work.B ? 1 : -1; Place(); ring.InvalidateVisual();
        }
        // Кнопку держат дольше полсекунды: она приподнимается и идёт за мышью, соседние расступаются. Отпустили: новый порядок сохраняется.
        const int LiftMs = 500; int held = -1, home, homeRow; DateTime heldAt; // held: где кнопка сейчас, home: где была
        bool Carry(Native.POINT p)
        {
            int n = ring.Items.Count; if (held >= n) { held = -1; return ring.Lifted = false; } Point o = Local(p); double r = Math.Sqrt(o.X * o.X + o.Y * o.Y); int at = ring.Lifted ? held : ring.Find(o.X, o.Y);
            if (!ring.Lifted)
            {
                if (at != held || r < Ring.Inner || r > Ring.Outer) { held = -1; return false; } if ((DateTime.Now - heldAt).TotalMilliseconds < LiftMs) return false;
                ring.Lifted = true; dial = ring.Dial = false; spun = -1; ring.Hub = false; Item x = ring.Items[held]; ring.Say = new[] { x.Name.Length > 0 ? x.Name : "Кнопка", ring.Rows < Config.MostRows ? "Наружу за край: новый ряд" : "Перенесите на новое место и отпустите" };
            }
            // Над полем под кольцом кнопка возвращается на своё место в кольце, а внизу видно, куда она встанет.
            bool low = r > Ring.Body - 6 * Ring.K && orbit.Offer(p, ring.Items[held]); if (low) { ring.Items = Shown(); held = home; ring.Sel = held; ring.Say = orbit.Aimed ? new[] { "Перенести под кольцо", "Отпустите: кнопка встанет сюда" } : new[] { "Перенести под кольцо", "Наведите на пунктирный кружок" }; ring.InvalidateVisual(); return true; }
            ring.Say = new[] { ring.Items[held].Name.Length > 0 ? ring.Items[held].Name : "Кнопка", ring.Rows < Config.MostRows ? "Наружу: новый ряд. Вниз, под кольцо: в поле кнопок" : "Можно перенести и вниз, под кольцо" };
            held = ring.Bring(held, o.X, o.Y); ring.Sel = held; return true;
        }
        // ---- кнопка из поля под кольцом ----
        // visit: кнопка, которую несут над кольцом. Соседние расступаются, как при переносе внутри кольца.
        Item visit; int visitAt = -1;
        public bool Full; // над кольцом держат кнопку, а свободного места нет
        public bool Visit(Item x, Native.POINT p)
        {
            Full = false;
            Point o = Local(p); double r = Math.Sqrt(o.X * o.X + o.Y * o.Y); if (!IsOpen || x == null || r > Ring.Body + 8 * Ring.K) { Unvisit(); return false; }
            if (visit == null) { int same = Config.Have(x); if (same < 0 && !Config.Room) { Full = true; return false; } ring.Items = Shown(); visit = same < 0 ? x.Copy() : ring.Items[same]; if (same < 0) { visit.Row = ring.Rows - 1; ring.Items.Add(visit); visitAt = ring.Items.Count - 1; } else visitAt = same; ring.Lifted = true; dial = ring.Dial = false; spun = -1; ring.Hub = false; }
            visitAt = ring.Bring(visitAt, o.X, o.Y); ring.Sel = visitAt; ring.Say = new[] { visit.Name.Length > 0 ? visit.Name : "Кнопка", "Отпустите: кнопка встанет в кольцо" }; ring.Calm = false; ring.Beat(); ring.InvalidateVisual(); return true;
        }
        public void Unvisit() { if (visit == null) return; visit = null; ring.Lifted = false; ring.Say = null; ring.Sel = -1; ring.Items = Shown(); ring.InvalidateVisual(); }
        // Отпустили над кольцом. true: кнопка теперь в нём.
        public bool Settle1() { if (visit == null) return false; Item x = visit; int at = visitAt, same = Config.Have(x); visit = null; ring.Lifted = false; ring.Say = null; ring.Sel = -1; try { if (same >= 0) Config.Move(same, at, x.Row); else Config.Insert(x, at, x.Row); ring.Items = Shown(); Widen(); return true; } catch (Exception ex) { ring.Items = Shown(); App.Notify("Кнопка не перенеслась", ex.Message); return false; } }
        // Действие кнопки: то же самое, что и щелчок по ней в кольце.
        public void Do(Item it)
        {
            if (it.Type == "volume" && IsOpen) { if (dial) Hush(); dial = true; used = DateTime.Now; Dial(); return; }
            if (IsSide(it.Type)) Beside(delegate { Actions.Run(it); }); else if (Fixed && Calm.Contains(it.Type)) Actions.Run(it); else Dismiss(it);
        }
        static List<Item> Shown() { return Config.Visible(Config.Items).Select(i => i.Copy()).ToList(); } // копии: пока кнопку несут, настройки не меняются
        // Рядов стало больше или меньше: кольцо другой ширины, всё вокруг встаёт заново.
        void Widen()
        {
            int now = Config.Levels(Config.Items); if (now == Ring.Levels) return; Ring.Levels = now; took = from = center; bool m = moved, h = byHand; orbit.Leave(); moved = true; Haul(new Native.POINT { X = center.X, Y = center.Y }); moved = m; byHand = h; ring.Say = null; Settle();
        }
        void Drop()
        {
            int from = home, to = held, row = ring.Items[held].Row; held = -1; ring.Lifted = false; ring.Say = null; Nook low = orbit.Landed();
            if (low != null) { Item x = Shown()[from]; bool drop = false; try { if (Config.Visible(Config.Items).Count <= Config.Fewest) throw new InvalidOperationException("В кольце должны остаться хотя бы три кнопки."); Dock1.Add(x, low); drop = true; Config.Remove(from); } catch (Exception ex) { App.Notify(drop ? "Кнопка осталась и в кольце" : "Кнопка не перенеслась", ex.Message); } ring.Sel = -1; ring.Items = Shown(); Widen(); return; }
            if (from == to && row == homeRow && ring.Rows == Ring.Levels) return;
            try { Config.Move(from, to, row); ring.Items = Shown(); Widen(); } catch (Exception ex) { ring.Items = Shown(); App.Notify("Порядок кнопок не сохранился", ex.Message); }
        }
        void Settle()
        {
            var mi = new Native.MONITORINFO(); mi.size = Marshal.SizeOf(mi); Native.GetMonitorInfo(Native.MonitorFromPoint(center, 2), ref mi);
            if (pinned) Side(mi.work); orbit.ShowAround(center, scale, mi.work, ring.Panel);
            if (pinned) { NeoWindow.Rearrange(); Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Yield)); }
        }
        // ---- «Оптимизировать окна» ----
        public Scene Look()
        {
            if (!IsOpen) return null; var mi = new Native.MONITORINFO(); mi.size = Marshal.SizeOf(mi); Native.GetMonitorInfo(Native.MonitorFromPoint(center, 2), ref mi); var s = new Scene { Mon = mi.mon, Work = mi.work, Dpi = dpi, Size = Config.Size, Cx = center.X, Cy = center.Y }; orbit.Survey(s);
            // Сверху вниз; окна, которые целиком закрыты другим, не считаются.
            var seen = new List<Rect>(); var all = new Rect(mi.mon.L, mi.mon.T, mi.mon.R - mi.mon.L, mi.mon.B - mi.mon.T); foreach (Hands.Win w in Hands.Windows())
            {
                Native.RECT r; if (s.Apps.Count == 12 || !Native.GetWindowRect(w.H, out r) || r.R - r.L < 60 || r.B - r.T < 40) continue; var q = new Rect(r.L, r.T, r.R - r.L, r.B - r.T); q.Intersect(all); if (q.IsEmpty || q.Width < 40 || q.Height < 40 || seen.Any(z => z.Contains(q))) continue; seen.Add(q); s.Apps.Add(new Tile { Name = w.App, X = q.X, Y = q.Y, W = q.Width, H = q.Height });
            }
            return s;
        }
        public void Clamp(bool on) { orbit.Lock(on); } public void Rebolt(Before b) { orbit.Relock(b); }
        public Before Laid() { Before b = orbit.Laid(); if (RingLock.On) { b.Lock = RingLock.Copy(); b.Kin = Machines.All.SelectMany(m => m.Services.Where(x => x.Placed).Select(x => new Kin0 { Id = m.Id, Type = x.Type, Name = x.Name, X = x.X, Y = x.Y })).ToList(); } b.Size = Config.Size; b.Cx = center.X; b.Cy = center.Y; return b; }
        // Кольцо переезжает и меняет размер, а круги собираются вокруг него на новых местах.
        void Move(int x, int y, double size, Action rounds)
        {
            Config.Size = Math.Round(Math.Max(Config.Least, Math.Min(1, size)), 2); sized = true; Keep(); if (!IsOpen) { rounds(); return; }
            orbit.Leave(); try { rounds(); } finally { moved = byHand = armed = true; dial = ring.Dial = false; busy = false; took = from = center; Haul(new Native.POINT { X = x, Y = y }); Settle(); }
        }
        public void Lay(Scene s) { Move((int)Math.Round(s.Cx), (int)Math.Round(s.Cy), s.Size, delegate { orbit.Put(s); }); }
        // Кольцо возвращается, только если оно всё ещё там, куда его поставил ИИ.
        public void Unlay(Before b) { bool same = Math.Abs(center.X - b.Nx) + Math.Abs(center.Y - b.Ny) < 6; Move(same ? b.Cx : center.X, same ? b.Cy : center.Y, b.Size, delegate { orbit.Back(b); }); }
        void Late() { if (NeoWindow.Waiting) Beside(delegate { NeoWindow.Return(true); }); }
        public void Beside(Action show, bool yield = true)
        {
            if (!IsOpen) { show(); return; }
            var mi = new Native.MONITORINFO(); mi.size = Marshal.SizeOf(mi); Native.GetMonitorInfo(Native.MonitorFromPoint(center, 2), ref mi); Side(mi.work);
            pinned = true;
            try { show(); } catch (Exception ex) { App.Notify("Не получилось открыть", ex.Message); }
            if (yield) Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Yield));
        }
        public void Refresh() { if (!IsOpen) return; held = -1; visit = null; ring.Lifted = false; ring.Sel = spun = -1; ring.Items = Shown(); Widen(); orbit.Redraw(); }
        // Вызывается и из потока мыши.
        public bool OverWindow(Native.POINT p)
        {
            if (!pinned) return false;
            bool own = Fixed && Math.Sqrt(Local(p).X * Local(p).X + Local(p).Y * Local(p).Y) <= Ring.Body; bool under = false; int m = (int)(Ring.Body * scale); // окно на весь экран лежит под закреплённым кольцом: щелчки по кольцу остаются кольцу
            foreach (Native.RECT r in mates) if (own && r.L < center.X - m && r.R > center.X + m && r.T < center.Y - m && r.B > center.Y + m) under = true; else if (p.X >= r.L && p.X < r.R && p.Y >= r.T && p.Y < r.B) return true;
            if (under) return false; IntPtr h = Native.WindowFromPoint(p); uint pid; // раскрытый список может выходить за край окна
            return h != IntPtr.Zero && h != hwnd && !orbit.Covers(p) && Native.GetWindowThreadProcessId(h, out pid) != 0 && (pid == Me || Web.Ours(pid));
        }
        public bool Passes(Native.POINT p) { return orbit.Covers(p) || OverWindow(p); }
        int cameAt; // когда кольцо открылось: второй курсор ведёт выбор, только если его двигали уже после этого
        double UpdateSel()
        {
            Native.POINT p; int x, y; if (NeoRingLink.Second.Leads(cameAt, out x, out y)) p = new Native.POINT { X = x, Y = y }; else Native.GetCursorPos(out p); return Aim(p);
        }
        bool Bolt(Native.POINT p) { Point o = Local(p); return Math.Abs(o.X) < 14 && Math.Abs(o.Y - Ring.LockY * Ring.K) < 14; }
        bool Nest(Native.POINT p) { Point o = Local(p); return Math.Abs(o.X) < 14 && Math.Abs(o.Y + Ring.LockY * Ring.K) < 14; } // значок совёнка
        // Правая кнопка по значку совёнка: меню с его жёрдочкой и кроваткой, кольцо остаётся.
        public bool Things(Native.POINT p) { if (!IsOpen || Passes(p) || !Nest(p)) return false; orbit.Nest(new Native.POINT { X = center.X, Y = (int)(center.Y - Ring.LockY * Ring.K * scale) }); return true; }
        double Aim(Native.POINT p)
        {
            if (!armed) armed = Math.Abs(p.X - start.X) + Math.Abs(p.Y - start.Y) > 16 * scale;
            ring.Say = armed ? orbit.Label(p) : null; ring.Hub = armed && !Passes(p) && Math.Sqrt(Local(p).X * Local(p).X + Local(p).Y * Local(p).Y) < Ring.Inner; if (ring.Hub) ring.Say = Fixed ? new[] { "Кольцо закреплено", "Щелчок открепит, потянуть — сдвинуть" } : new[] { "Закрепить кольцо", "Щелчок закрепит, потянуть — сдвинуть" };
            ring.Awake = Owl.Here; ring.OnOwl = ring.Hub && Nest(p); if (ring.OnOwl) { ring.Hub = false; ring.Say = ring.Awake ? new[] { "Совёнок", "Щелчок: домой. Правая: его вещи" } : new[] { "Совёнок", "Щелчок: позвать. Правая: его вещи" }; }
            ring.Locked = RingLock.On; ring.OnLock = ring.Hub && Bolt(p); if (ring.OnLock) { ring.Hub = false; ring.Say = RingLock.On ? new[] { "Круги на замке", "Щелчок: снова двигаются за кольцом" } : new[] { "Закрепить круги", "Кнопки пойдут за кольцом, круги останутся" }; }
            double x = (p.X - center.X) / scale, y = (p.Y - center.Y) / scale, r = Math.Sqrt(x * x + y * y);
            ring.Sel = !armed || r < Ring.Inner || Passes(p) || r > (Fixed ? Ring.Body : Ring.Outer) ? -1 : ring.Find(x, y);
            if (spun >= 0 && (Passes(p) || Math.Abs(p.X - spunAt.X) + Math.Abs(p.Y - spunAt.Y) > 12 * scale)) spun = -1;
            if (spun >= 0) ring.Sel = spun;
            // Громкость настроили и увели мышь: ползунок с подписью уходит сам.
            if (dial) { if (drag || OnBoard(p) || ring.Sel >= 0 && ring.Items[ring.Sel].Type == "volume") used = DateTime.Now; else if ((DateTime.Now - used).TotalMilliseconds > 2000) dial = false; }
            Dial();
            return r;
        }
        // keepInCenter: колёсико отпустили, не сдвинув мышь, значит меню остаётся открытым.
        public void Commit(bool keepInCenter)
        {
            Native.POINT p; Native.GetCursorPos(out p); Commit(keepInCenter, p);
        }
        // Щелчок второго курсора по кольцу, без мыши. false: там не кольцо.
        public bool Touch(Native.POINT p) { if (!IsOpen || Outside(p) || Passes(p)) return false; Grab(p); Commit(false, p); return true; }
        void Commit(bool keepInCenter, Native.POINT p)
        {
            if (!IsOpen) return;
            if (ring.Lifted) { Carry(p); Drop(); return; } held = -1;
            if (haul) { Haul(p); haul = false; Keep(); if (moved) Settle(); else if (orbit.Asks) orbit.Release(p); else if (Bolt(p)) orbit.Lock(!RingLock.On); else if (Nest(p)) Owl.Toggle(new Point(center.X, center.Y - Ring.LockY * Ring.K * scale)); else Pin(!Fixed); return; } // не сдвинули: обычный щелчок в центре
            bool slid = drag; if (drag) { Slide(p); drag = false; } double r = Aim(p); if (slid) return;
            if (dial && OnBoard(p)) { if (Local(p).X < Ring.From - 14) Hush(); return; }
            if (armed && ring.Sel >= 0 && ring.Items[ring.Sel].Type == "volume" && !orbit.Covers(p)) { if (dial) Hush(); dial = true; used = DateTime.Now; Dial(); return; }
            if (!armed) { if (!keepInCenter) Dismiss(null); else Late(); return; }
            if (orbit.Release(p)) return;
            if (ring.Sel >= 0 && IsSide(ring.Items[ring.Sel].Type)) { Item it = ring.Items[ring.Sel]; Beside(delegate { Actions.Run(it); }); }
            else if (ring.Sel >= 0) { if (Fixed && Calm.Contains(ring.Items[ring.Sel].Type)) Actions.Run(ring.Items[ring.Sel]); else Dismiss(ring.Items[ring.Sel]); }
            else if (Fixed) Late();
            else if (!keepInCenter || r > Ring.Outer) Dismiss(null); else Late();
        }
        public void Dismiss(Item run) { if (run == null) Leave(null); else Leave(delegate { Actions.Run(run); }); }
        public void NewSpace() { orbit.Create(); }
        public void EditSpace(string id) { orbit.Change(id); }
        public void Relink(string id, List<string> links) { orbit.Relink(id, links); }
        public void Leave(Action after)
        {
            if (!IsOpen) return;
            if (NeoWindow.Busy1 == 0) NeoWindow.HideAll(); // вышли из NeoRing или выбрали другое: нужное окно действие откроет само
            RingTime.Stop(); Keep(); held = -1; visit = null; ring.Lifted = false; dial = drag = haul = false; IsOpen = false; pinned = false; mates = new Native.RECT[0]; NeoWindow.Ring = null; NeoWindow.Room = double.PositiveInfinity; NeoWindow.Restore();
            track.Stop(); Fixed = busy = false; Key();
            // Действие запускаем после исчезновения меню, чтобы оно не попало на скриншот.
            orbit.Leave();
            ring.Close(delegate { Hide(); if (after != null) after(); });
        }
        // Прокрутка перебирает кнопки по кругу: вниз — по часовой стрелке. Выбор держится, пока мышь не сдвинут.
        int spun = -1, notch; Native.POINT spunAt;
        // ---- громкость ----
        // Щелчок по «Громкости» оставляет ползунок на экране (dial), пока им пользуются. Повторный щелчок или значок динамика выключает и включает звук.
        bool dial, drag; DateTime heard, used; // used: когда громкость трогали в последний раз
        Point Local(Native.POINT p) { return new Point((p.X - center.X) / scale, (p.Y - center.Y) / scale); }
        bool OnBoard(Native.POINT p) { return ring.Dial && ring.Board.Contains(Local(p)); }
        void Hear() { double v; bool m; if (Volume.Read(out v, out m)) { ring.Level = v; ring.Muted = m; } heard = DateTime.Now; }
        void Dial()
        {
            bool on = dial || ring.Sel >= 0 && ring.Sel < ring.Items.Count && ring.Items[ring.Sel].Type == "volume"; if (on && (!ring.Dial || (DateTime.Now - heard).TotalMilliseconds > 300)) Hear(); ring.Dial = on; if (!on) ring.Tried = false;
        }
        void Hush() { used = DateTime.Now; if (Volume.Mute(!ring.Muted)) Hear(); else Native.Keys(0xAD); }
        void Louder(int delta) { used = DateTime.Now; ring.Tried = true; Hear(); if (Volume.Set(Math.Round(ring.Level * 100 + delta / 30.0) / 100)) Hear(); else Native.Keys((byte)(delta > 0 ? 0xAF : 0xAE)); }
        void Slide(Native.POINT p) { used = DateTime.Now; ring.Tried = true; double v = Math.Max(0, Math.Min(1, (Local(p).X - Ring.From) / (Ring.To - Ring.From))); if (Math.Abs(v - ring.Level) < .004 && !ring.Muted) return; if (Volume.Set(v)) Hear(); }
        // Левую кнопку нажали на ползунке: дальше он идёт за мышью.
        public void Grab(Native.POINT p)
        {
            if (!IsOpen) return; Point o = Local(p); if (Math.Sqrt(o.X * o.X + o.Y * o.Y) < Ring.Inner) { haul = true; moved = false; took = p; from = center; return; }
            if (!(dial && OnBoard(p))) { Aim(p); if (ring.Sel >= 0 && !Passes(p)) { held = home = ring.Sel; homeRow = ring.Items[held].Row; heldAt = DateTime.Now; } return; } double x = Local(p).X; if (x >= Ring.From - 14 && x <= Ring.To + 14) { drag = true; Slide(p); }
        }
        public void Wheel(int delta)
        {
            if (!IsOpen || ring.Lifted) return;
            Native.POINT p; Native.GetCursorPos(out p); if (haul) { Resize(delta, p); return; } if (orbit.Zoom(p, delta)) return; // над кругом колёсико меняет его размер
            if (dial || !Spin(delta, p)) Louder(delta);
        }
        // false: курсор стоит на «Громкости», там колёсико меняет звук.
        bool Spin(int delta, Native.POINT p)
        {
            Aim(p); int n = ring.Items.Count;
            if (Passes(p) || n == 0) return true;
            if (spun < 0 && ring.Sel >= 0 && ring.Items[ring.Sel].Type == "volume") return false;
            if (Math.Sign(delta) != Math.Sign(notch)) notch = 0;
            notch += delta; int steps = notch / 120; notch -= steps * 120; // у тачпада шаги мельче, чем у колёсика
            if (steps == 0) return true;
            int from = ring.Sel >= 0 ? ring.Sel : steps < 0 ? -1 : n;
            spun = ((from - steps) % n + n) % n; spunAt = p; armed = true; Aim(p); return true;
        }
    }

    // Перехват мыши в отдельном потоке, чтобы анимация не тормозила курсор.
    class MouseHook
    {
        static readonly UIntPtr Mark = new UIntPtr(0x4E454F52);
        readonly Overlay ui;
        readonly Native.HookProc proc;
        readonly BlockingCollection<uint> inject = new BlockingCollection<uint>();
        WF.Timer hold; IntPtr hook;
        enum Mid { Idle, Pending, Opening, Passing, Again }
        Mid mid; Native.POINT start; bool eatLeft, eatRight, right; // right: удерживают правую кнопку, а не колёсико
        readonly HashSet<int> eaten = new HashSet<int>(); // нажатие досталось кольцу, значит и отпускание программе не отдаём
        int tapped; bool tap; Native.POINT tapAt; // прошлый короткий щелчок правой: второй рядом сразу открывает кольцо
        public volatile bool Enabled = true;

        public MouseHook(Overlay o)
        {
            ui = o; proc = Proc;
            new Thread(delegate() { foreach (uint f in inject.GetConsumingEnumerable()) Native.mouse_event(f, 0, 0, 0, Mark); }) { IsBackground = true }.Start();
            var th = new Thread(delegate()
            {
                hold = new WF.Timer { Interval = Config.HoldMs };
                hold.Tick += delegate { hold.Stop(); if (mid == Mid.Pending) OpenMenu(); };
                hook = Native.SetWindowsHookEx(14, proc, Native.GetModuleHandle(null), 0);
                if (hook == IntPtr.Zero) App.Notify("NeoRing", "Не удалось подключиться к мыши.");
                var loose = new WF.Timer { Interval = 500 }; loose.Tick += delegate { Loose.Check(); }; loose.Start();
                WF.Application.Run();
            }) { IsBackground = true, Priority = ThreadPriority.Highest };
            th.SetApartmentState(ApartmentState.STA);
            th.Start();
        }
        public void Stop() { if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook); }
        void Post(Action a) { ui.Dispatcher.BeginInvoke(DispatcherPriority.Send, a); }
        int opened; void OpenMenu() { mid = Mid.Opening; opened = Environment.TickCount; Native.POINT p = start; Post(delegate { ui.OpenAt(p); }); }
        static bool Gaming() { int s; return Native.SHQueryUserNotificationState(out s) == 0 && s == 3; }

        IntPtr Proc(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0)
            {
                var e = (Native.MSLL)Marshal.PtrToStructure(l, typeof(Native.MSLL));
                if ((ulong)e.extra.ToInt64() != Mark.ToUInt64() && Handle((int)w, e)) return new IntPtr(1);
            }
            return Native.CallNextHookEx(hook, code, w, l);
        }
        // Кнопку, которой открывают кольцо, отпустили.
        bool Up(uint down, uint up)
        {
            Mid was = mid; mid = Mid.Idle; if (was == Mid.Idle) return false;
            if (was == Mid.Pending) { hold.Stop(); if (right) { tap = true; tapped = Environment.TickCount; tapAt = start; } inject.Add(down); inject.Add(up); }
            else if (was == Mid.Passing) inject.Add(up);
            else { bool keep = was == Mid.Opening; Post(delegate { ui.Commit(keep); }); }
            return true;
        }
        // Вместе с Ctrl, Shift, Alt или левой кнопкой у правой свои дела в программах.
        static bool Held() { return new[] { 0x10, 0x11, 0x12, 0x01 }.Any(k => Native.GetAsyncKeyState(k) < 0); }
        bool Handle(int msg, Native.MSLL e)
        {
            bool open = ui.IsOpen;
            int vk = msg == 0x0204 || msg == 0x0205 ? 2 : msg == 0x0207 || msg == 0x0208 ? 4 : msg == 0x020B || msg == 0x020C ? 4 + (int)(e.data >> 16) : 0;
            if ((vk == 2 && DrawWindow.FromPhone || vk == 4) && mid == Mid.Idle && HotKeys.Listen == null && !eaten.Contains(vk) && !(eatRight && vk == 2) && (!open || ui.OverWindow(e.pt) || ui.Outside(e.pt)) && DrawWindow.Takes(e.pt)) { tap = false; return false; } // над листом «Рисования» средняя и правая с телефона открывают его круги
            if (vk > 0 && mid == Mid.Idle)
            {
                if (msg == 0x0204 || msg == 0x0207 || msg == 0x020B)
                {
                    eaten.Remove(vk); var hear = HotKeys.Listen; var c = new Combo { Vk = vk, Mod = Combo.Now() }; // окно «Чем открывать кольцо» ждёт кнопку
                    if (hear != null) { if (c.Bad != null) return false; eaten.Add(vk); hear(c); return true; }
                    if (Enabled && HotKeys.Pressed(vk)) { eaten.Add(vk); Post(ui.Toggle); return true; }
                }
                else if (eaten.Remove(vk)) return true;
            }
            switch (msg)
            {
                case 0x0200: // движение: раннее перетаскивание колёсиком отдаём программе
                    if (mid == Mid.Pending && Math.Abs(e.pt.X - start.X) + Math.Abs(e.pt.Y - start.Y) > (right ? 10 : 24))
                    { hold.Stop(); mid = Mid.Passing; inject.Add(right ? 0x08u : 0x20u); }
                    return false;
                case 0x0207:
                    if (right && mid != Mid.Idle) return false;
                    if (open && !ui.Outside(e.pt)) { right = false; mid = Mid.Again; return true; }
                    if (!Config.Wheel && (Config.Right || HotKeys.List.Length > 0) || !Enabled || Gaming()) return false; // хотя бы один способ открыть кольцо остаётся всегда
                    start = e.pt; right = false; hold.Interval = Config.HoldMs;
                    if (Config.Instant) OpenMenu(); else { mid = Mid.Pending; hold.Start(); }
                    return true;
                case 0x0208: return !right && Up(0x20, 0x40);
                case 0x0201: if (open && !ui.Passes(e.pt)) { if (ui.Outside(e.pt)) { ui.Away(); return false; } eatLeft = true; Native.POINT at = e.pt; Post(delegate { ui.Grab(at); }); return true; } return false;
                case 0x0202: if (eatLeft) { eatLeft = false; Post(delegate { ui.Commit(false); }); return true; } return false;
                case 0x0204:
                    if (open) { if (ui.Passes(e.pt)) return false; if (!ui.Outside(e.pt)) { eatRight = true; return true; } }
                    // Короткий щелчок и перетаскивание правой кнопкой возвращаем программе.
                    // Отпускание могло до нас не дойти (блокировка экрана, окно администратора). Кольцо закрыто, значит, ничего уже не держат.
                    if (!open && (mid == Mid.Again || mid == Mid.Opening && unchecked(Environment.TickCount - opened) > 1000 || right)) { hold.Stop(); mid = Mid.Idle; }
                    if (!Config.Right || !Enabled || mid != Mid.Idle || Held() || Gaming()) { tap = false; return false; }
                    bool twice = tap && unchecked(Environment.TickCount - tapped) <= Native.DoubleMs && Math.Abs(e.pt.X - tapAt.X) + Math.Abs(e.pt.Y - tapAt.Y) <= 10; tap = false;
                    if (twice) { start = e.pt; right = true; Native.HideMenu(); OpenMenu(); return true; }
                    start = e.pt; right = true; mid = Mid.Pending; hold.Interval = Config.RightMs; hold.Start(); return true;
                case 0x0205: if (right && mid != Mid.Idle) return Up(0x08, 0x10); if (eatRight) { eatRight = false; Native.POINT up1 = e.pt; Post(delegate { if (!ui.Things(up1)) ui.Dismiss(null); }); return true; } return false;
                case 0x020A: if (open && (ui.Hauling || ui.Lugging || !ui.OverWindow(e.pt) && (ui.Passes(e.pt) || !ui.Outside(e.pt)))) { int dl = (short)(e.data >> 16); Post(delegate { ui.Wheel(dl); }); return true; } return false;
            }
            return false;
        }
    }

    class Settings : NeoWindow
    {
        public const string Theme = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<SolidColorBrush x:Key='plate' Color='#00000000'/>
<Style TargetType='TextBlock'><Setter Property='Foreground' Value='#D8F6FF'/></Style>
<Style TargetType='TextBox'><Setter Property='Background' Value='#1A7FC8E8'/><Setter Property='Foreground' Value='White'/><Setter Property='CaretBrush' Value='#22E6FF'/><Setter Property='SelectionBrush' Value='#FF3DA8'/><Setter Property='BorderThickness' Value='0'/><Setter Property='Padding' Value='10,0'/><Setter Property='Height' Value='34'/><Setter Property='VerticalContentAlignment' Value='Center'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'><Grid><Grid x:Name='b'><Border Margin='0' Opacity='0.22' CornerRadius='16' Background='{TemplateBinding Background}'/><Border Margin='2' Opacity='0.3' CornerRadius='14' Background='{TemplateBinding Background}'/><Border Margin='4' Opacity='0.45' CornerRadius='12' Background='{TemplateBinding Background}'/><Border Margin='6' Opacity='1' CornerRadius='10' Background='{TemplateBinding Background}'/></Grid><Rectangle x:Name='l' Height='2' Margin='14,0,14,3' VerticalAlignment='Bottom' Opacity='0' IsHitTestVisible='False'><Rectangle.Fill><LinearGradientBrush EndPoint='1,0'><GradientStop Color='#0022E6FF' Offset='0'/><GradientStop Color='#FF22E6FF' Offset='.5'/><GradientStop Color='#0022E6FF' Offset='1'/></LinearGradientBrush></Rectangle.Fill></Rectangle><ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/></Grid>
<ControlTemplate.Triggers><MultiTrigger><MultiTrigger.Conditions><Condition Property='IsKeyboardFocused' Value='True'/><Condition Property='IsReadOnly' Value='False'/></MultiTrigger.Conditions><Setter TargetName='l' Property='Opacity' Value='1'/></MultiTrigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='Button'><Setter Property='Background' Value='#1022E6FF'/><Setter Property='Foreground' Value='#8FF1FF'/><Setter Property='BorderThickness' Value='0'/><Setter Property='Height' Value='34'/><Setter Property='Padding' Value='16,0'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Grid Background='Transparent'><Grid x:Name='b'><Border Margin='0' Opacity='0.22' CornerRadius='16' Background='{TemplateBinding Background}'/><Border Margin='2' Opacity='0.3' CornerRadius='14' Background='{TemplateBinding Background}'/><Border Margin='4' Opacity='0.45' CornerRadius='12' Background='{TemplateBinding Background}'/><Border Margin='6' Opacity='1' CornerRadius='10' Background='{TemplateBinding Background}'/></Grid><Border x:Name='h' CornerRadius='16' Opacity='0' IsHitTestVisible='False'><Border.Background><RadialGradientBrush RadiusX='.62' RadiusY='.95'><GradientStop Color='#A0FF3DA8' Offset='0'/><GradientStop Color='#00FF3DA8' Offset='1'/></RadialGradientBrush></Border.Background></Border><Border x:Name='k' CornerRadius='16' Opacity='0' IsHitTestVisible='False'><Border.Background><RadialGradientBrush RadiusX='.62' RadiusY='.95'><GradientStop Color='#9022E6FF' Offset='0'/><GradientStop Color='#0022E6FF' Offset='1'/></RadialGradientBrush></Border.Background></Border><ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/></Grid>
<ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='k' Property='Opacity' Value='1'/></Trigger><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='h' Property='Opacity' Value='1'/><Setter Property='Foreground' Value='White'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='.6'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='CheckBox'><Setter Property='Foreground' Value='#D8F6FF'/><Setter Property='Margin' Value='0,5'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'><StackPanel Orientation='Horizontal' Background='Transparent'><Grid Width='36' Height='20' Margin='6,4,0,4'><Border x:Name='b' CornerRadius='10' Background='#4A7FC8E8'/><Ellipse x:Name='m' Width='14' Height='14' Margin='3,0' Fill='#D8F6FF' HorizontalAlignment='Left'/></Grid><ContentPresenter Margin='10,0,10,0' VerticalAlignment='Center'/></StackPanel>
<ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='#FFC22F80'/><Setter TargetName='m' Property='Fill' Value='White'/><Setter TargetName='m' Property='HorizontalAlignment' Value='Right'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='Background' Value='#FF2A86A0'/></Trigger><MultiTrigger><MultiTrigger.Conditions><Condition Property='IsKeyboardFocused' Value='True'/><Condition Property='IsChecked' Value='True'/></MultiTrigger.Conditions><Setter TargetName='b' Property='Background' Value='#FFFF3DA8'/></MultiTrigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ComboBoxItem'><Setter Property='Foreground' Value='#D8F6FF'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'><Grid Background='Transparent'><Border x:Name='h' CornerRadius='16' Opacity='0' IsHitTestVisible='False'><Border.Background><RadialGradientBrush RadiusX='.62' RadiusY='.95'><GradientStop Color='#B0FF3DA8' Offset='0'/><GradientStop Color='#00FF3DA8' Offset='1'/></RadialGradientBrush></Border.Background></Border><ContentPresenter Margin='14,7'/></Grid>
<ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='h' Property='Opacity' Value='1'/><Setter Property='Foreground' Value='White'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ComboBox'><Setter Property='Foreground' Value='White'/><Setter Property='Height' Value='34'/><Setter Property='MaxDropDownHeight' Value='340'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'><Grid>
<ToggleButton Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'><ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Grid Background='Transparent'><Grid x:Name='b'><Border Margin='0' Opacity='0.22' CornerRadius='16' Background='#1022E6FF'/><Border Margin='2' Opacity='0.3' CornerRadius='14' Background='#1022E6FF'/><Border Margin='4' Opacity='0.45' CornerRadius='12' Background='#1022E6FF'/><Border Margin='6' Opacity='1' CornerRadius='10' Background='#1022E6FF'/></Grid><Border x:Name='h' CornerRadius='16' Opacity='0' IsHitTestVisible='False'><Border.Background><RadialGradientBrush RadiusX='.62' RadiusY='.95'><GradientStop Color='#A0FF3DA8' Offset='0'/><GradientStop Color='#00FF3DA8' Offset='1'/></RadialGradientBrush></Border.Background></Border><Path Data='M0,0 L4,4 L8,0' Stroke='#22E6FF' StrokeThickness='1.8' StrokeStartLineCap='Round' StrokeEndLineCap='Round' HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,12,0'/></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='h' Property='Opacity' Value='1'/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template></ToggleButton><Rectangle x:Name='l' Height='2' Margin='14,0,14,3' VerticalAlignment='Bottom' Opacity='0' IsHitTestVisible='False'><Rectangle.Fill><LinearGradientBrush EndPoint='1,0'><GradientStop Color='#0022E6FF' Offset='0'/><GradientStop Color='#FF22E6FF' Offset='.5'/><GradientStop Color='#0022E6FF' Offset='1'/></LinearGradientBrush></Rectangle.Fill></Rectangle>
<ContentPresenter IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' Margin='12,0,24,0' VerticalAlignment='Center'/>
<Popup x:Name='PART_Popup' IsOpen='{TemplateBinding IsDropDownOpen}' Placement='Bottom' AllowsTransparency='True' Focusable='False'><Grid Margin='0,4,10,10'><Grid x:Name='p'><Border Margin='0' Opacity='0.22' CornerRadius='18' Background='#F2101B2C'/><Border Margin='2' Opacity='0.3' CornerRadius='16' Background='#F2101B2C'/><Border Margin='4' Opacity='0.45' CornerRadius='14' Background='#F2101B2C'/><Border Margin='6' Opacity='1' CornerRadius='12' Background='#F2101B2C'/></Grid><ScrollViewer Margin='8,10' MinWidth='{TemplateBinding ActualWidth}' MaxHeight='{TemplateBinding MaxDropDownHeight}'><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer></Grid></Popup></Grid>
<ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='l' Property='Opacity' Value='1'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ListBoxItem'><Setter Property='Foreground' Value='White'/><Setter Property='Margin' Value='0,0,0,2'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'><Grid Background='Transparent'><Border Margin='4' CornerRadius='12' Background='#8C24506A'/><Grid x:Name='b' Opacity='0'><Border Margin='0' Opacity='0.22' CornerRadius='16' Background='#FF7A2A5E'/><Border Margin='2' Opacity='0.3' CornerRadius='14' Background='#FF7A2A5E'/><Border Margin='4' Opacity='0.45' CornerRadius='12' Background='#FF7A2A5E'/><Border Margin='6' Opacity='1' CornerRadius='10' Background='#FF7A2A5E'/></Grid><Border x:Name='h' CornerRadius='16' Opacity='0' IsHitTestVisible='False'><Border.Background><RadialGradientBrush RadiusX='.62' RadiusY='.95'><GradientStop Color='#6022E6FF' Offset='0'/><GradientStop Color='#0022E6FF' Offset='1'/></RadialGradientBrush></Border.Background></Border><ContentPresenter Margin='14,10,12,10'/></Grid>
<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='h' Property='Opacity' Value='1'/></Trigger><Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Opacity' Value='1'/><Setter Property='Foreground' Value='White'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='Slider'><Setter Property='Height' Value='32'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'><Grid Background='Transparent'><Border Height='6' CornerRadius='3' Background='#4A7FC8E8' VerticalAlignment='Center'/><Track x:Name='PART_Track'><Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Grid Background='Transparent'><Border Height='6' CornerRadius='3' Background='#22E6FF' VerticalAlignment='Center'/></Grid></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton><Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Ellipse Width='20' Height='20' Fill='#FF3DA8'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Grid></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ToolTip'><Setter Property='Foreground' Value='#D8F6FF'/><Setter Property='HasDropShadow' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToolTip'><Grid><Grid x:Name='b'><Border Margin='0' Opacity='0.22' CornerRadius='14' Background='#F2101B2C'/><Border Margin='2' Opacity='0.3' CornerRadius='12' Background='#F2101B2C'/><Border Margin='4' Opacity='0.45' CornerRadius='10' Background='#F2101B2C'/><Border Margin='6' Opacity='1' CornerRadius='8' Background='#F2101B2C'/></Grid><ContentPresenter Margin='14,10'><ContentPresenter.Resources><Style TargetType='TextBlock'><Setter Property='Foreground' Value='#D8F6FF'/><Setter Property='TextWrapping' Value='Wrap'/><Setter Property='MaxWidth' Value='380'/></Style></ContentPresenter.Resources></ContentPresenter></Grid></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ContextMenu'><Setter Property='Foreground' Value='#D8F6FF'/><Setter Property='HasDropShadow' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContextMenu'><Grid Margin='0,4,10,10'><Grid x:Name='p'><Border Margin='0' Opacity='0.22' CornerRadius='18' Background='#F2101B2C'/><Border Margin='2' Opacity='0.3' CornerRadius='16' Background='#F2101B2C'/><Border Margin='4' Opacity='0.45' CornerRadius='14' Background='#F2101B2C'/><Border Margin='6' Opacity='1' CornerRadius='12' Background='#F2101B2C'/></Grid><ScrollViewer Margin='8,10' MaxHeight='420'><ItemsPresenter/></ScrollViewer></Grid></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='MenuItem'><Setter Property='Foreground' Value='#D8F6FF'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'><Grid Background='Transparent'><Border x:Name='h' CornerRadius='16' Opacity='0' IsHitTestVisible='False'><Border.Background><RadialGradientBrush RadiusX='.62' RadiusY='.95'><GradientStop Color='#B0FF3DA8' Offset='0'/><GradientStop Color='#00FF3DA8' Offset='1'/></RadialGradientBrush></Border.Background></Border><ContentPresenter ContentSource='Header' Margin='16,8'/></Grid>
<ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='h' Property='Opacity' Value='1'/><Setter Property='Foreground' Value='White'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ScrollBar'><Setter Property='Width' Value='8'/><Setter Property='MinWidth' Value='8'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Grid Background='Transparent'><Border Background='#607FC8E8' CornerRadius='2' Margin='3,4,1,4'/></Grid></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></ControlTemplate></Setter.Value></Setter><Style.Triggers><Trigger Property='Orientation' Value='Horizontal'><Setter Property='Width' Value='Auto'/><Setter Property='MinWidth' Value='0'/><Setter Property='Height' Value='9'/><Setter Property='MinHeight' Value='9'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Track x:Name='PART_Track'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Grid Background='Transparent'><Border Background='#607FC8E8' CornerRadius='2' Margin='4,4,4,1'/></Grid></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></ControlTemplate></Setter.Value></Setter></Trigger></Style.Triggers></Style>
</ResourceDictionary>";
        // Окна NeoRing: ни рамок, ни прямоугольников. Формы мягкие, края растворяются, наведение светится.
        public static ResourceDictionary Skin() { return (ResourceDictionary)Hue.Parse(Theme); }
        public const string Glyphs = "\uE774\uE8B7\uEC4F\uE893\uE722\uE77F\uE767\uE70B\uE72E\uE7FC\uE715\uE8BD\uE8EF\uE943\uE713\uE80F\uE734\uE714\uE896\uE7F4\uE7E8\uE8EA\uE719\uE91B\uE721\uE716\uE70F\uE787\uEB51\uE897\uE8F1\uE968\uE720";
        readonly TextBlock how = new TextBlock { TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(20, 12, 20, 0), LineHeight = 21 };
        void Explain() { bool none = byWheel.IsChecked != true && byRight.IsChecked != true && HotKeys.List.Length > 0; if (none) { how.Text = "Нажмите «" + HotKeys.List[0].Name + "» и щёлкните по нужному сектору."; return; } how.Text = (byWheel.IsChecked == true ? "Зажмите колёсико мыши" : "Подержите правую кнопку мыши") + ", ведите к сектору и отпустите. Или отпустите на месте и щёлкните по нужному сектору."; }
        class Row { public ComboBox Glyph, Type; public TextBox Name, Target; public Button Browse, Level; public int Ring; }
        readonly List<Row> rows = new List<Row>();
        readonly Ring preview = new Ring { Width = 350, Height = 350 };
        readonly CheckBox byWheel = new CheckBox { Content = "колёсиком", ToolTip = "Если выключить, колёсико работает в программах как обычно, а кольцо открывает правая кнопка", Margin = new Thickness(0, 4, 0, 0) };
        readonly CheckBox byRight = new CheckBox { Content = "правой кнопкой", ToolTip = "Дважды щёлкните правой кнопкой или подержите её полсекунды, не двигая мышь. Один короткий щелчок работает как обычно", Margin = new Thickness(0, 4, 0, 0) };
        readonly CheckBox instant = new CheckBox { Content = "Сразу по щелчку", ToolTip = "Колёсико открывает кольцо без удержания. Обычный щелчок колёсиком в программах перестанет работать", Margin = new Thickness(0, 2, 0, 4) };
        readonly CheckBox auto = new CheckBox { Content = "Вместе с Windows", ToolTip = "Запускать NeoRing при включении компьютера", Margin = new Thickness(12, 2, 0, 4) };
        readonly ComboBox lines = new ComboBox { Width = 132, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Линии к рабочим областям" }, colors = new ComboBox { Width = 132, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Цветовая гамма программы" };
        const string Swatch = @"<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><StackPanel Orientation='Horizontal'><Ellipse Width='13' Height='13' Fill='{Binding One}'/><Ellipse Width='13' Height='13' Margin='-4,0,8,0' Fill='{Binding Two}'/><TextBlock Text='{Binding Name}'/></StackPanel></DataTemplate>";
        readonly TextBlock msg = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        readonly TextBlock tip = Plate(new TextBlock { FontSize = 12, Text = "Щёлкните по строке, чтобы изменить её", VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left });
        readonly StackPanel left = new StackPanel { Width = 350, Margin = new Thickness(0, 0, 24, 0), VerticalAlignment = VerticalAlignment.Center };
        Row edit; // строка, у которой сейчас показано поле «что открыть»
        bool filling;

        // Рядом с кольцом образец не нужен: изменения видно на самом кольце.
        protected override void Narrow(double max) { bool slim = max < 850; left.Visibility = slim ? Visibility.Collapsed : Visibility.Visible; Width = slim ? 464 : 838; }
        public Settings() : base("Настройки NeoRing", false)
        {
            SizeToContent = SizeToContent.Height; Width = 838;
            var grid = new Grid(); var one = new Grid { Height = 32, Width = 392, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 4) }; one.Children.Add(tip);
            foreach (double w in new double[] { 58, 140, 170, 32 }) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w) });
            for (int i = 0; i < Config.Count; i++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(19.5) });
                var r = new Row { Glyph = new ComboBox { FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 16 }, Type = new ComboBox(), Name = new TextBox { MaxLength = 30 }, Target = new TextBox(), Browse = new Button { Content = "…", Padding = new Thickness(0), ToolTip = "Выбрать программу" } };
                foreach (char g in Glyphs) r.Glyph.Items.Add(g.ToString()); foreach (string g in Pics.All) r.Glyph.Items.Add(g); foreach (MyIcon g in MyIcons.All) r.Glyph.Items.Add(g.Code); r.Glyph.ItemTemplate = Pics.Template;
                foreach (var t in Config.Types) r.Type.Items.Add(t[1]);
                Put(grid, r.Glyph, i, 0); Put(grid, r.Name, i, 1); Put(grid, r.Type, i, 2); r.Target.Margin = new Thickness(0, 0, 40, 0); r.Browse.Width = 32; r.Browse.HorizontalAlignment = HorizontalAlignment.Right; one.Children.Add(r.Target); one.Children.Add(r.Browse);
                r.Level = new Button { Content = "1", Padding = new Thickness(0), FontSize = 12, ToolTip = "Ряд кольца: 1 внутренний. Щелчок меняет ряд" }; Put(grid, r.Level, i, 3); r.Level.Height = 20.5; r.Glyph.Height = r.Name.Height = r.Type.Height = 20.5; r.Glyph.ToolTip = "Значок"; r.Name.ToolTip = "Название"; r.Type.ToolTip = "Что делает"; r.Target.ToolTip = "Программа, папка или сайт";
                Row row = r;
                r.Glyph.SelectionChanged += delegate { Refresh(row); };
                r.Type.SelectionChanged += delegate { Refresh(row); };
                foreach (UIElement el in new UIElement[] { r.Glyph, r.Name, r.Type, r.Target, r.Browse, r.Level })
                { el.MouseEnter += delegate { Highlight(row); }; el.GotKeyboardFocus += delegate { edit = row; Highlight(row); }; }
                r.Level.Click += delegate { int top = Config.Levels(Read()); row.Ring = (row.Ring + 1) % Math.Min(Config.MostRows, top + 1); Numbers(); preview.Items = Config.Visible(Read()); Highlight(row); };
                r.Browse.Click += delegate
                {
                    var d = new OpenFileDialog { Title = "Что открывать?", Filter = "Программы и ярлыки|*.exe;*.lnk;*.url;*.bat|Все файлы|*.*", DereferenceLinks = false };
                    if (d.ShowDialog(this) != true) return;
                    row.Target.Text = "\"" + d.FileName + "\"";
                    if (row.Name.Text.Length == 0) row.Name.Text = Path.GetFileNameWithoutExtension(d.FileName);
                };
                rows.Add(r);
            }
            var save = new Button { Content = "Сохранить", Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)), Foreground = Brushes.White, Margin = new Thickness(10, 0, 0, 0), IsDefault = true };
            var reset = new Button { Content = "Исходные", ToolTip = "Вернуть исходные кнопки в кольце и ряды под ним" };
            save.Click += delegate { Save(); };
            reset.Click += delegate { docked = true; Fill(Config.Defaults()); Say("Подставлены. Сохраните.", false); };
            var foot = new DockPanel { Margin = new Thickness(0, 10, 0, 0) }; msg.FontSize = 12;
            DockPanel.SetDock(save, Dock.Right); DockPanel.SetDock(reset, Dock.Right);
            foot.Children.Add(save); foot.Children.Add(reset); foot.Children.Add(Plate(msg)); msg.HorizontalAlignment = HorizontalAlignment.Left;

            var right = new StackPanel { Width = 392 };
            right.Children.Add(new ScrollViewer { Content = grid, Height = 19.5 * Config.Shown1 + 3, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); right.Children.Add(one);
            var ways = new StackPanel { Orientation = Orientation.Horizontal }; ways.Children.Add(Plate(new TextBlock { Text = "Открывать", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) })); ways.Children.Add(byWheel); byRight.Margin = new Thickness(12, 4, 0, 0); ways.Children.Add(byRight); right.Children.Add(ways); System.Windows.Automation.AutomationProperties.SetName(byWheel, "Открывать колёсиком мыши"); System.Windows.Automation.AutomationProperties.SetName(byRight, "Открывать двойным щелчком или удержанием правой кнопки"); var two = new StackPanel { Orientation = Orientation.Horizontal }; two.Children.Add(instant); two.Children.Add(auto); right.Children.Add(two); foreach (var t in Config.LineTypes) lines.Items.Add(t[1]);
            colors.ItemTemplate = (DataTemplate)Hue.Parse(Swatch); foreach (Scheme s in Hue.All) colors.Items.Add(s); System.Windows.Automation.AutomationProperties.SetName(colors, "Цветовая гамма"); System.Windows.Automation.AutomationProperties.SetName(lines, "Линии к рабочим областям");
            var pair = new DockPanel(); DockPanel.SetDock(lines, Dock.Right); DockPanel.SetDock(colors, Dock.Left); Func<string, Dock, TextBlock> word = (x, at) => { var b = Plate(new TextBlock { Text = x, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }); DockPanel.SetDock(b, at); return b; };
            pair.Children.Add(word("Цвета", Dock.Left)); pair.Children.Add(colors); pair.Children.Add(lines); pair.Children.Add(word("Линии", Dock.Right)); pair.Children.Add(new Border());
            var keep = new Button { Content = "Память ▾", Height = 28, Padding = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Где лежат снимки и промты общей памяти" };
            keep.Click += delegate { MemoryStore.Menu(this, keep, Say); }; var own = new Button { Content = "Значки", Height = 28, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Нарисовать свой значок фигурами или попросить ИИ" }; own.Click += delegate { App.ShowIcons(); };
            Action more = delegate { foreach (Row r in rows) foreach (MyIcon g in MyIcons.All) if (!r.Glyph.Items.Contains(g.Code)) r.Glyph.Items.Add(g.Code); preview.InvalidateVisual(); }; Action<int, string> put = (i, g) => { more(); if (i < rows.Count) rows[i].Glyph.SelectedItem = g; }; Action<int, int, int> moved = (a, b, c) => { Fill(Config.Shifted(Read(), a, b, c)); preview.Items = Config.Visible(Read()); }; Action<int, Item> swapped = (n, x) => { if (n < 0) Fill(Config.Items); else { var l = Read(); l[n] = x.Copy(); Fill(l); } preview.Items = Config.Visible(Read()); }; Config.Swapped += swapped; Closed += delegate { Config.Swapped -= swapped; }; Config.Moved += moved; MyIcons.Changed += more; MyIcons.Placed += put; Closed += delegate { Config.Moved -= moved; MyIcons.Changed -= more; MyIcons.Placed -= put; };
            var hot = new Button { Content = "Клавиши", ToolTip = "Свои клавиши, сочетания и кнопки мыши, которые открывают кольцо", Height = 28, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 0) }; hot.Click += delegate { App.ShowKeys(); }; var tel = new Button { Content = "Телефон", ToolTip = "Подключение телефона и код", Height = 28, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 0) }; tel.Click += delegate { App.ShowPhone(); };
            Action known = delegate { bool live = Link.On; tel.Content = (live ? "● " : "○ ") + "Телефон: " + Link.State; if (live) { tel.Foreground = Brushes.White; tel.Background = PhoneWindow.Wine; } else { tel.ClearValue(Control.ForegroundProperty); tel.ClearValue(Control.BackgroundProperty); } tel.ToolTip = (Link.Said.Length > 0 && Link.Paired ? Link.Said + ". " : "") + "Щелчок: подключение телефона, код и разрешения"; }; Link.Changed += known; Closed += delegate { Link.Changed -= known; }; known();
            var line = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) }; var levels = new Button { Content = "Ряды ▾", ToolTip = "Сколько рядов кнопок в кольце", Height = 28, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 0) }; levels.Click += delegate { var m = new ContextMenu { PlacementTarget = levels, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom }; for (int i = 1; i <= Config.MostRows; i++) { int want = i; var x = new MenuItem { Header = i == 1 ? "Все кнопки в один ряд" : "Разложить в " + (i == 2 ? "два ряда" : "три ряда") }; x.Click += delegate { var l = Read(); Config.Spread(l, want); Fill(l); Say("Разложены. Сохраните.", false); }; m.Items.Add(x); } m.IsOpen = true; };
            foreach (Button b in new[] { hot, own, levels, tel, keep }) line.Children.Add(b); right.Children.Add(line); right.Children.Add(pair); right.Children.Add(foot);
            left.Children.Add(preview);
            left.Children.Add(Plate(how));
            var root = new StackPanel { Orientation = Orientation.Horizontal };
            root.Children.Add(left); root.Children.Add(right);
            Body = root;

            instant.IsChecked = Config.Instant; byRight.IsChecked = Config.Right; auto.IsChecked = Config.AutoStart; lines.SelectedIndex = Array.FindIndex(Config.LineTypes, t => t[0] == Config.Lines); colors.SelectedItem = Hue.Find(Config.Colors);
            byWheel.IsChecked = Config.Wheel || !Config.Right && HotKeys.List.Length == 0; instant.IsEnabled = byWheel.IsChecked == true;
            // Выключить оба способа нельзя: иначе кольцо нечем открыть.
            byWheel.Click += delegate { Say("", false); instant.IsEnabled = byWheel.IsChecked == true; if (byWheel.IsChecked != true && byRight.IsChecked != true && HotKeys.List.Length == 0) { byRight.IsChecked = true; Say("Кольцо будет открывать правая кнопка.", false); } Explain(); };
            byRight.Click += delegate { Say("", false); if (byWheel.IsChecked != true && byRight.IsChecked != true && HotKeys.List.Length == 0) { byWheel.IsChecked = instant.IsEnabled = true; Say("Кольцо будет открывать колёсико.", false); } Explain(); };
            Explain();
            Fill(Config.Items);
            preview.Open();
            // Выбранную гамму сначала примеряет только кольцо слева, а вся программа перекрашивается по «Сохранить».
            colors.SelectionChanged += delegate
            {
                var s = colors.SelectedItem as Scheme; if (s == null) return;
                preview.Look = s; preview.InvalidateVisual();
                Say(s == Hue.Now ? "" : "Так будет выглядеть кольцо. Сохраните, чтобы перекрасить всю программу.", false);
            };
            Closed += delegate { preview.Animate(false); };
        }
        static void Put(Grid g, FrameworkElement e, int r, int c) { Grid.SetRow(e, r); Grid.SetColumn(e, c); e.Margin = new Thickness(0, 0, 8, 0); g.Children.Add(e); }
        void Say(string s, bool bad) { msg.Text = s; msg.Foreground = new SolidColorBrush(bad ? Hue.Rgb(0xFF, 0x7A, 0xC2) : Hue.Rgb(0x22, 0xE6, 0xFF)); }
        void Fill(List<Item> items)
        {
            filling = true;
            for (int i = 0; i < rows.Count; i++)
            {
                Item it = items[i]; Row r = rows[i];
                if (!r.Glyph.Items.Contains(it.Glyph)) r.Glyph.Items.Add(it.Glyph);
                r.Ring = it.Row; r.Glyph.SelectedItem = it.Glyph; r.Name.Text = it.Name; r.Target.Text = it.Target;
                r.Type.SelectedIndex = Array.FindIndex(Config.Types, t => t[0] == it.Type);
            }
            Numbers(); filling = false;
            foreach (Row r in rows) Refresh(r);
        }
        void Numbers() { var l = Read(); for (int i = 0; i < rows.Count; i++) { rows[i].Ring = l[i].Row; rows[i].Level.Content = (l[i].Row + 1).ToString(); System.Windows.Automation.AutomationProperties.SetName(rows[i].Level, "Ряд " + (l[i].Row + 1) + ": " + l[i].Name); } }
        List<Item> Read()
        {
            var l = rows.Select(r => new Item((string)r.Glyph.SelectedItem, r.Name.Text.Trim(), Config.Types[r.Type.SelectedIndex][0], r.Target.Text.Trim()) { Row = r.Ring }).ToList(); Config.Pack(l); return l;
        }
        void Refresh(Row r)
        {
            if (filling) return;
            if (r.Type.IsKeyboardFocusWithin) edit = r;
            preview.Items = Config.Visible(Read()); preview.Fit(175);
            Highlight(r);
        }
        void Highlight(Row r)
        {
            // Поле не зависит от наведения: иначе по пути к нему мышь переключала бы строки.
            bool run = edit != null && Config.Types[edit.Type.SelectedIndex][0] == "run";
            foreach (Row x in rows) x.Target.Visibility = x.Browse.Visibility = run && x == edit ? Visibility.Visible : Visibility.Collapsed;
            tip.Visibility = run ? Visibility.Collapsed : Visibility.Visible;
            var all = Read(); int i = rows.IndexOf(r);
            preview.Sel = all[i].Type == "none" ? -1 : Config.Visible(all).IndexOf(all[i]);
            preview.InvalidateVisual();
        }
        bool docked; // нажали «Исходные»: ряды кнопок под кольцом тоже вернутся
        void Save()
        {
            var list = Read();
            if (Config.Visible(list).Count < 3) { Say("Оставьте хотя бы три сектора.", true); return; }
            int bad = list.FindIndex(x => x.Type == "run" && x.Target.Length == 0);
            if (bad >= 0) { edit = rows[bad]; Highlight(edit); Say("Укажите, что открывать.", true); rows[bad].Target.Focus(); return; }
            try
            {
                Config.Items = list; Config.Instant = instant.IsChecked == true; Config.Right = byRight.IsChecked == true; Config.Wheel = byWheel.IsChecked == true; App.Hint(); Config.Lines = Config.LineTypes[lines.SelectedIndex][0]; Config.Colors = ((Scheme)colors.SelectedItem).Id;
                Config.Save(); App.RefreshRing(); if (docked) { Dock1.Reset(); docked = false; }
                if (Config.AutoStart != (auto.IsChecked == true)) Config.AutoStart = auto.IsChecked == true;
                Hue.Use(Hue.Find(Config.Colors)); // окна перекрашиваются на месте, перезапуск не нужен
                Say("Сохранено.", false);
            }
            catch (Exception ex) { Say("Не удалось сохранить: " + ex.Message, true); }
        }
    }

    static class App
    {
        static string Tip { get { return !Config.Wheel && !Config.Right && HotKeys.List.Length > 0 ? "NeoRing: " + HotKeys.List[0].Name : Config.Wheel || !Config.Right ? "NeoRing: зажмите колёсико мыши" : "NeoRing: подержите правую кнопку мыши"; } }
        public static void Hint() { if (tray != null) tray.Text = Tip; }
        static WF.NotifyIcon tray; static Settings settings; static Life life; static Guide guide; static MemoryWindow memory; static ServerWindow server; static VoiceWindow voice; static Application app; static Overlay overlay;

        public static bool RingFixed { get { return RingOpen && overlay.Fixed; } }
        public static void RaiseRing() { if (RingFixed) overlay.Raise(); } // закреплённое кольцо остаётся выше развёрнутого окна
        public static bool RingOpen { get { return overlay != null && overlay.IsOpen; } }
        // Впереди сейчас появится чужое окно, например терминал: кольцо не должно его закрывать.
        public static void CloseRing() { if (!RingOpen) return; if (overlay.Dispatcher.CheckAccess()) overlay.Leave(null); else overlay.Dispatcher.BeginInvoke(new Action(CloseRing)); }
        // Сначала кольцо исчезает, потом действие: снимку экрана и чужим программам оно мешает.
        public static void Clear(Action a) { if (RingOpen) overlay.Leave(delegate { try { a(); } catch (Exception ex) { Notify("Не получилось", ex.Message); } }); else a(); }
        public static void Beside(Action a) { if (overlay != null) overlay.Beside(a); else a(); }
        // Без игры открывается страница проектов.
        static EngineWindow engine; public static void ShowEngine(Game g = null)
        {
            if (g == null && engine != null) { engine.Wake(); return; }
            if (engine == null) { engine = new EngineWindow(g); engine.Closed += delegate { engine = null; }; engine.Show(); } else if (g != null && (engine.AtHome || engine.G == null || engine.G.Dir != g.Dir)) engine.Open(g); engine.Wake();
        }
        static GamesWindow games; public static void ShowGames(Game g = null) { if (games == null) { games = new GamesWindow(); games.Closed += delegate { games = null; }; games.Show(); } if (g != null) games.Pick(g); games.Wake(); }
        static TennisWindow tennis; public static void ShowTennis() { if (tennis == null) { tennis = new TennisWindow(); tennis.Closed += delegate { tennis = null; }; tennis.Show(); } tennis.Wake(); }
        // Каждое нажатие: новое окошко, а с нетронутым списком программ бывает одно.
        public static void ShowWidget() { ProgWindow w = ProgWindow.Empty1; if (w == null) NewWidget(); else w.Wake(); } public static void NewWidget() { var w = new ProgWindow(); w.Show(); w.Wake(); }
        static PlayerWindow player; public static void ShowPlayer() { if (player == null) { player = new PlayerWindow(); player.Closed += delegate { player = null; }; player.Show(); } player.Wake(); }
        static SpeechWindow speech, gameSpeech; public static void ShowSpeech() { if (speech == null) { speech = new SpeechWindow(null); speech.Closed += delegate { speech = null; }; speech.Show(); } speech.Wake(); }
        public static void ShowGameSpeech(Game g) { if (gameSpeech != null) gameSpeech.Close(); var w = gameSpeech = new SpeechWindow(g); w.Closed += delegate { if (gameSpeech == w) gameSpeech = null; }; w.Show(); w.Wake(); }
        static GameSoundsWindow gameSounds; public static void ShowGameSounds(Game g) { if (gameSounds != null) gameSounds.Close(); var w = gameSounds = new GameSoundsWindow(g); w.Closed += delegate { if (gameSounds == w) gameSounds = null; }; w.Show(); w.Wake(); }
        static GamePadWindow gamePad; public static void ShowGamePad(Game g) { if (gamePad != null) gamePad.Close(); var w = gamePad = new GamePadWindow(g); w.Closed += delegate { if (gamePad == w) gamePad = null; }; w.Show(); w.Wake(); }
        public static void GamesAgain() { if (games != null) games.Again(); if (speech != null) speech.Again(); if (gameSpeech != null) gameSpeech.Again(); }
        static IconWindow gameIcon; public static void ShowGameIcon(Game g) { if (gameIcon != null) gameIcon.Close(); var w = gameIcon = new IconWindow(g); w.Closed += delegate { if (gameIcon == w) gameIcon = null; }; w.Show(); w.Wake(); }
        static GameMenuWindow gameMenu; public static void ShowGameMenu(Game g) { if (gameMenu != null && gameMenu.Of.Dir == g.Dir) { gameMenu.Wake(); return; } if (gameMenu != null) gameMenu.Close(); var w = gameMenu = new GameMenuWindow(g); w.Closed += delegate { if (gameMenu == w) gameMenu = null; }; w.Show(); w.Wake(); }
        static PuckKeysWindow puckKeys; public static void ShowPuckKeys() { if (puckKeys == null) { puckKeys = new PuckKeysWindow(); puckKeys.Closed += delegate { puckKeys = null; }; puckKeys.Show(); } puckKeys.Wake(); }
        static KeysWindow keys; public static void ShowKeys() { if (keys == null) { keys = new KeysWindow(); keys.Closed += delegate { keys = null; }; keys.Show(); } keys.Wake(); }
        static PhoneWindow phone; public static void ShowPhone() { if (phone == null) { phone = new PhoneWindow(); phone.Closed += delegate { phone = null; }; phone.Show(); } phone.Wake(); }
        static bool enabled = true; public static List<Combo> Keys() { return HotKeys.Apply(enabled); } // снова слушать свои клавиши
        // Телефон или меню просят показать кольцо у курсора.
        public static void CallRing() { if (overlay != null) overlay.Dispatcher.BeginInvoke(new Action(overlay.Toggle)); }
        public static void RefreshRing() { if (overlay != null) overlay.Refresh(); }

        public static void Tell(string title, string text) { var a = System.Windows.Application.Current; if (a != null) a.Dispatcher.BeginInvoke(new Action(delegate { Notify(title, text); })); } // то же из фона
        public static void Notify(string title, string text)
        {
            if (app != null) app.Dispatcher.BeginInvoke(new Action(delegate { if (tray != null) Balloon.Show(tray, title, string.IsNullOrEmpty(text) ? " " : text); }));
        }
        public static void ShowSettings()
        {
            if (settings == null) { settings = new Settings(); settings.Closed += delegate { settings = null; }; settings.Show(); }
            else settings.Arrange();
            settings.Wake();
        }
        public static void ShowBrowser() { BrowserWindow w = BrowserWindow.Waiting1; if (w == null) NewBrowser(); else w.Front(); } // каждое нажатие — новое окно, пустая строка бывает одна
        // Закладки браузера. from: окно, в котором открыть выбранную.
        static SiteMarksWindow marks; public static void ShowMarks(BrowserWindow from) { if (marks == null) { marks = new SiteMarksWindow(); marks.Closed += delegate { marks = null; }; marks.Show(); } marks.From = from; marks.Wake(); }
        static SurfWindow surf; public static void ShowSurf(string tab, BrowserWindow from) { if (surf == null) { surf = new SurfWindow(); surf.Closed += delegate { surf = null; }; surf.Show(); } surf.From = from; surf.Tab(tab); surf.Wake(); }
        public static BrowserWindow NewBrowser(string url = null, BrowserWindow from = null) { var w = new BrowserWindow { opener = from }; w.Show(); w.Wake(); if (url != null) w.Go(url); return w; }
        static CameraWindow camera, webcam; static TemplatesWindow templates;
        public static void ShowWebcam() { if (webcam == null) { webcam = new CameraWindow(true); webcam.Closed += delegate { webcam = null; }; webcam.Show(); } webcam.Wake(); }
        public static void ShowCamera()
        {
            if (camera == null) { camera = new CameraWindow(); camera.Closed += delegate { camera = null; }; camera.Show(); }
            camera.Wake();
        }
        static GrokWindow grok; static TunerWindow tuner; static PianoWindow piano; static CryptoWindow crypto; static LifeMapWindow map; static FeelWindow feel; static MedsWindow meds;
        public static void ShowMeds() { if (meds == null) { meds = new MedsWindow(); meds.Closed += delegate { meds = null; }; meds.Show(); } meds.Wake(); }
        static ShellWindow shells; public static void ShowConsole() { if (shells == null) { shells = new ShellWindow(); shells.Closed += delegate { shells = null; }; shells.Show(); } shells.Wake(); }
        static RecordWindow record; public static void ShowRecord() { if (record == null) { record = new RecordWindow(); record.Closed += delegate { record = null; }; record.Show(); } record.Wake(); }
        public static void ShowText() { TextWindow.Fresh(); }
        static DrawWindow draw; public static void ShowDraw(string id = null) { if (draw == null) { draw = new DrawWindow(); draw.Closed += delegate { draw = null; }; draw.Show(); } draw.Wake(); if (id != null) draw.Open(id); }
        static BoardWindow board; public static void ShowBoard() { if (board == null) { board = new BoardWindow(); board.Closed += delegate { board = null; }; board.Show(); } board.Wake(); }
        // Передать задачи в сессию ИИ. done приходит, только если передали.
        static HandoffWindow handoff; public static void Handoff(List<Card> cards, Action<string> done) { if (handoff != null) handoff.Close(); var w = handoff = new HandoffWindow(cards); w.Closed += delegate { if (handoff == w) handoff = null; if (w.Done != null) done(w.Done); }; w.Show(); w.Wake(); }
        // Промт со снимками экранов в любую сессию. Снимки делаются до того, как окно появится.
        static HandoffWindow prompt; public static void ShowPrompt() { if (prompt == null) { prompt = new HandoffWindow(null); prompt.Closed += delegate { prompt = null; }; prompt.Show(); } prompt.Wake(); }
        public static void MemoryPick(string flow, string project = null) { if (memory != null) memory.Pick(true, flow, project); } public static void MemoryFind(string f) { if (memory != null) memory.Find(f); }
        public static void ShowFeel() { if (feel == null) { feel = new FeelWindow(); feel.Closed += delegate { feel = null; }; feel.Show(); } feel.Wake(); }
        public static PianoWindow ShowPiano() { if (piano == null) { piano = new PianoWindow(); piano.Closed += delegate { piano = null; }; piano.Show(); } piano.Wake(); return piano; }
        static IconWindow icons; public static void ShowIcons() { if (icons == null) { icons = new IconWindow(); icons.Closed += delegate { icons = null; }; icons.Show(); } icons.Wake(); }
        static StudioWindow studio; public static void ShowStudio() { if (studio == null) { studio = new StudioWindow(); studio.Closed += delegate { studio = null; }; studio.Show(); } studio.Wake(); }
        public static void ShowCrypto() { if (crypto == null) { crypto = new CryptoWindow(); crypto.Closed += delegate { crypto = null; }; crypto.Show(); } crypto.Wake(); }
        static AlertsWindow alerts; public static void ShowAlerts() { if (alerts == null) { alerts = new AlertsWindow(); alerts.Closed += delegate { alerts = null; }; alerts.Show(); } alerts.Wake(); }
        public static void ShowMap() { if (map == null) { map = new LifeMapWindow(); map.Closed += delegate { map = null; }; map.Show(); } map.Wake(); }
        public static void ShowSessions() { OpenSession(null, null, null); }
        // kit: чьи сессии, null: те, что смотрели последними; from: новая сессия из рабочей области; id: открыть эту сессию.
        public static void OpenSession(Kit kit, Space from, string id)
        {
            if (grok == null) { grok = new GrokWindow(); grok.Closed += delegate { grok = null; }; grok.Show(); }
            if (kit != null) grok.Use(kit); grok.Wake(); if (from != null) grok.Begin(from); else if (id != null) grok.Open(id);
        }
        // Claude или Grok закончил работу или ждёт разрешения. Если его окно и так перед глазами, не отвлекаем.
        public static void SessionDone(Kit kit, string id, string title, string text)
        {
            if (kit != Kit.Mix && Kit.Mix.Owns(id)) return; // об этом скажет сама переписка NeoRing
            if (app != null) app.Dispatcher.BeginInvoke(new Action(delegate { if (grok == null || !grok.IsActive) Notify(kit.Name + ": " + title, text); }));
        }
        public static void ShowTuner()
        {
            if (tuner == null) { tuner = new TunerWindow(); tuner.Closed += delegate { tuner = null; }; tuner.Show(); }
            tuner.Wake();
        }
        static MoneyWindow money; static DoWindow act;
        static TidyWindow tidy; public static void ShowTidy() { if (tidy == null) { tidy = new TidyWindow(); tidy.Closed += delegate { tidy = null; }; tidy.Show(); } tidy.Wake(); }
        public static Scene Look(NeoWindow me, Dictionary<string, NeoWindow> wins)
        {
            Scene s = overlay == null ? null : overlay.Look(); wins.Clear(); if (s == null) return null; foreach (NeoWindow w in NeoWindow.Near(me)) { Native.RECT r = w.Place; if ((r.L + r.R) / 2 < s.Mon.L || (r.L + r.R) / 2 >= s.Mon.R || (r.T + r.B) / 2 < s.Mon.T || (r.T + r.B) / 2 >= s.Mon.B) continue; string id = "w" + (s.Wins.Count + 1); wins[id] = w; s.Wins.Add(new Tile { Id = id, X = r.L, Y = r.T, W = r.R - r.L, H = r.B - r.T }); } return s;
        }
        public static Before Laid() { return overlay.Laid(); }
        public static void Lay(Scene s, Dictionary<string, NeoWindow> wins) { overlay.Lay(s); foreach (Tile t in s.Wins) { NeoWindow w; if (wins.TryGetValue(t.Id, out w)) w.Put(t.X, t.Y, t.W, t.H); } }
        public static void Unlay(Before b) { overlay.Unlay(b); } public static bool Opened { get { return overlay != null && overlay.IsOpen; } } public static bool Touch(int x, int y) { return overlay != null && overlay.Touch(new Native.POINT { X = x, Y = y }); } public static void Bolt(bool on) { overlay.Clamp(on); } public static void Rebolt(Before b) { overlay.Rebolt(b); }
        static SaverWindow saver; public static void ShowSaver() { if (saver == null) { saver = new SaverWindow(); saver.Closed += delegate { saver = null; }; saver.Show(); } saver.Wake(); }
        public static void ShowMoney() { if (money == null) { money = new MoneyWindow(); money.Closed += delegate { money = null; }; money.Show(); } money.Wake(); }
        // Окно «Выполнить действия» для шаблона: не показывается, пока нечего спросить.
        public static DoWindow Acting(Doer j) { if (act == null) { act = new DoWindow(); act.Closed += delegate { act = null; }; } j.Quiet = true; act.Take(j); return act; }
        public static void ShowAct() { if (act == null) { act = new DoWindow(); act.Closed += delegate { act = null; }; act.Show(); } act.Wake(); }
        static RemindWindow reminders;
        public static void ShowReminders(string text)
        {
            if (reminders == null) { reminders = new RemindWindow(); reminders.Closed += delegate { reminders = null; }; reminders.Show(); }
            reminders.Wake(); if (text != null) reminders.Suggest(text);
        }
        public static void ShowTemplates()
        {
            if (templates == null) { templates = new TemplatesWindow(); templates.Closed += delegate { templates = null; }; templates.Show(); }
            templates.Wake();
        }
        // Сессия сервера закончила работу или ждёт разрешения.
        public static void ServerDone(ServerJob j, string text)
        {
            text = System.Text.RegularExpressions.Regex.Replace(text ?? "", @"\s+", " ").Trim(); if (server == null || !server.IsActive) Notify("Сервер: " + j.Title, text.Length > 200 ? text.Substring(0, 200) + "…" : text);
        }
        // Открыть этот сервер, а если указан сервис, сразу показать его состояние.
        public static void OpenServer(string id, Service s) { ShowServer(); server.Choose(id, s); }
        public static void ShowServer()
        {
            if (server == null) { server = new ServerWindow(); server.Closed += delegate { server = null; }; server.Show(); }
            server.Wake();
        }
        static FoodWindow food;
        public static void ShowFood() { if (food == null) { food = new FoodWindow(); food.Closed += delegate { food = null; }; food.Show(); } food.Activate(); }
        public static void ShowFood(string file) { ShowFood(); food.Find(file); }
        public static void ShowMemory()
        {
            if (memory == null) { memory = new MemoryWindow(); memory.Closed += delegate { memory = null; }; memory.Show(); }
            memory.Wake();
        }
        public static void ShowVoice()
        {
            if (voice != null) { voice.Wake(); voice.Listen(); return; }
            var w = voice = new VoiceWindow(); w.Closed += delegate { if (voice == w) voice = null; };
            w.Show(); w.Wake();
        }
        public static void NewSpace() { if (overlay != null) overlay.NewSpace(); }
        static CodeWindow code;
        public static void ShowCode()
        {
            if (code == null) { code = new CodeWindow(); code.Closed += delegate { code = null; }; code.Show(); }
            code.Wake();
        }
        // Для телефона: то же окно, но на экране оно не появляется.
        public static CodeWindow Coding() { if (code == null) { code = new CodeWindow(); code.Closed += delegate { code = null; }; code.Refresh(); } return code; }
        // Закрыться и запустить другую версию: пробную или прежнюю.
        static bool? swap; static bool again;
        public static bool Running { get { return tray != null; } }
        // Что прервал бы перезапуск. null: ничего.
        public static string Taken
        {
            get
            {
                if (PadKit.Now != null && PadKit.Now.Taping) return "В студии идёт запись."; if (overlay != null && overlay.Hauling) return "Вы переносите кольцо.";
                foreach (Window w in app.Windows)
                {
                    if (w is CodeWindow) continue; System.Reflection.FieldInfo f = w.GetType().GetField("running", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic); Process p = f == null ? null : f.GetValue(w) as Process;
                    try { if (p != null && !p.HasExited) return "В окне «" + w.Title + "» ещё работает ИИ."; } catch (InvalidOperationException) { }
                }
                return GrokBuild.Working || Kit.Claude.Working || Kit.Cursor.Working || Kit.Mix.Working ? "В одной из сессий ещё работает ИИ." : null;
            }
        }
        public static void Reload() { again = true; app.Shutdown(); }
        public static void Restart(bool back) { swap = back; app.Shutdown(); }
        // Чат рабочей области: у каждой своё окно.
        static readonly Dictionary<string, Room> rooms = new Dictionary<string, Room>();
        public static void EditSpace(string id) { if (overlay != null) overlay.EditSpace(id); }
        public static void Relink(string id, List<string> links) { overlay.Relink(id, links); }
        public static void ShowRoom(Space s, string note = null)
        {
            Room w; if (!rooms.TryGetValue(s.Id, out w)) { w = rooms[s.Id] = new Room(s); w.Closed += delegate { rooms.Remove(s.Id); }; w.Show(); }
            w.Wake(); if (note != null) w.OpenNote(note);
        }
        // Область изменили (s) или удалили (null).
        public static void RoomChanged(string id, Space s) { Room w; if (rooms.TryGetValue(id, out w)) { if (s != null) w.Update(s); else w.Close(); } }
        public static void ShowGuide()
        {
            Desk().Wake();
        }
        // Вопросы «Что дальше?» нужны и телефону, когда окно на компьютере закрыто.
        public static Guide Desk() { if (guide == null) { guide = new Guide(); guide.Closed += delegate { guide = null; }; } return guide; }
        public static void ShowLife(bool ai)
        {
            if (life == null) { life = new Life(ai); life.Closed += delegate { life = null; }; life.Show(); }
            else life.SetMode(ai);
            life.Wake();
        }
        // Промт или снимок из общей памяти сразу уходит выбранному ИИ.
        public static void AskAi(string q, byte[] jpg) { ShowLife(true); life.Give(q, jpg); }
        static void Shot(FrameworkElement e, string file)
        {
            var bmp = new RenderTargetBitmap((int)e.ActualWidth, (int)e.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(e);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(file)) enc.Save(f);
        }

        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length > 2 && args[0] == "--vst") { Environment.ExitCode = VstRoom.Main1(args); return; } // отдельный процесс для плагина студии
            if (NeoRingLink.Vds.AnswerSsh(args)) return; // пароль для ssh, запущенного отсюда
            if (args.Length == 2 && args[0] == Shells.Key) { Environment.ExitCode = Shells.Type(args[1]); return; } // помощник: печатает команду в чужую консоль
            AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false); AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false); // длинные пути папок
            Web.Prepare(); bool first = !Config.Load(); if (args.Length == 3 && args[0] == "--pair") { Environment.ExitCode = Link.Pair(args[1], args[2]); return; }
            if (args.Length == 3 && args[0] == "--link-test") { Link.Test(args[1], args[2], Environment.GetEnvironmentVariable("NEORING_TEST_PIPE")); var ta = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; ta.Startup += delegate { Link.Begin(ta.Dispatcher); }; ta.Run(); return; }
            if (args.Length == 2 && args[0].StartsWith("--shot")) // снимок окна настроек в PNG, для проверки вёрстки
            {
                Window w = args[0] == "--shot" ? (Window)new Settings() : args[0] == "--shot-browser" ? (Window)new BrowserWindow() : args[0] == "--shot-guide" ? (Window)new Guide() : args[0] == "--shot-space" ? (Window)new SpaceEditor(new Space()) : new Life(args[0] == "--shot-life");
                w.Left = -4000; w.WindowStartupLocation = WindowStartupLocation.Manual; w.ShowInTaskbar = false; w.ShowActivated = false;
                w.Show();
                var tm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                tm.Tick += delegate { Shot((FrameworkElement)VisualTreeHelper.GetChild(w, 0), args[1]); Dispatcher.CurrentDispatcher.InvokeShutdown(); };
                if (args[1] != "-") tm.Start(); // "-": просто показать окно, для автотестов
                w.Closed += delegate { Dispatcher.CurrentDispatcher.InvokeShutdown(); };
                Dispatcher.Run(); return;
            }
            bool mine;
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, "NeoRing.ShowSettings", out mine))
            {
                if (!mine) { Native.AllowSetForegroundWindow(-1); signal.Set(); return; } // уже запущена: открыть настройки
                app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher)); // иначе то, что ждёт до Run, продолжится в чужом потоке и уронит программу
                try { if (Config.AutoStart) Config.AutoStart = true; } catch (Exception) { } // обновить путь, если файл перенесли
                overlay = new Overlay();
                app.Dispatcher.BeginInvoke(new Action(delegate { try { BrowserWindow.Back(); } catch (Exception ex) { Notify("Окошки браузера не открылись", ex.Message); } try { ProgWindow.Back(); } catch (Exception ex) { Notify("Окошки с программами не вернулись", ex.Message); } try { Owl.Back(); } catch (Exception) { } try { TextWindow.Back(); } catch (Exception ex) { Notify("Документы не открылись", ex.Message); } })); // закреплённые окошки
                var mouse = new MouseHook(overlay);
                tray = new WF.NotifyIcon { Text = Tip, Icon = System.Drawing.Icon.ExtractAssociatedIcon(Config.Exe), Visible = true };
                var menu = new WF.ContextMenuStrip { Renderer = new NeoMenu() };
                menu.Items.Add("Заметки", null, delegate { ShowLife(false); });
                menu.Items.Add("Создать рабочую область", null, delegate { overlay.NewSpace(); });
                menu.Items.Add("Улучшить жизнь", null, delegate { ShowLife(true); });
                menu.Items.Add("Изменить NeoRing", null, delegate { ShowCode(); });
                menu.Items.Add("Напоминания", null, delegate { ShowReminders(null); });
                menu.Items.Add("Сессии Claude Code, Grok и Cursor", null, delegate { ShowSessions(); });
                menu.Items.Add("Выполнить действия", null, delegate { ShowAct(); });
                menu.Items.Add("Сбережения", null, delegate { ShowMoney(); });
                menu.Items.Add(Saver.Title, null, delegate { ShowSaver(); });
                menu.Items.Add("Таск трекер", null, delegate { ShowBoard(); });
                menu.Items.Add("Рисование", null, delegate { ShowDraw(); });
                menu.Items.Add("Консоль", null, delegate { ShowConsole(); });
                menu.Items.Add("Запись экрана", null, delegate { ShowRecord(); });
                menu.Items.Add("Медикаменты", null, delegate { ShowMeds(); });
                menu.Items.Add("Рассказать о самочувствии", null, delegate { ShowFeel(); });
                menu.Items.Add("Карта жизни", null, delegate { ShowMap(); });
                menu.Items.Add("Криптовалюты", null, delegate { ShowCrypto(); });
                menu.Items.Add("Пианино", null, delegate { ShowPiano(); });
                menu.Items.Add("Студия", null, delegate { ShowStudio(); });
                menu.Items.Add("Создание игр", null, delegate { ShowEngine(); });
                menu.Items.Add("Настольный теннис", null, delegate { ShowTennis(); });
                menu.Items.Add("Окошко с программой", null, delegate { ShowWidget(); });
                menu.Items.Add("Плеер", null, delegate { ShowPlayer(); });
                menu.Items.Add("Генерация звуков", null, delegate { ShowSpeech(); });
                menu.Items.Add("Свои значки", null, delegate { ShowIcons(); });
                menu.Items.Add("Гитарный тюнер", null, delegate { ShowTuner(); });
                menu.Items.Add("Шаблоны действий", null, delegate { ShowTemplates(); });
                menu.Items.Add("Сделать фото", null, delegate { ShowCamera(); });
                menu.Items.Add("ВебКамера", null, delegate { ShowWebcam(); });
                menu.Items.Add("Совёнок", null, delegate { Owl.Toggle(); });
                menu.Items.Add("Телефон", null, delegate { ShowPhone(); });
                menu.Items.Add("Чем открывать кольцо", null, delegate { ShowKeys(); });
                menu.Items.Add("Настройки", null, delegate { ShowSettings(); });
                var on = new WF.ToolStripMenuItem("Включено") { Checked = true, CheckOnClick = true };
                on.CheckedChanged += delegate { mouse.Enabled = enabled = on.Checked; Keys(); };
                menu.Items.Add(on);
                menu.Items.Add("Выход", null, delegate { app.Shutdown(); });
                tray.ContextMenuStrip = menu;
                tray.DoubleClick += delegate { ShowSettings(); };
                var wait = ThreadPool.RegisterWaitForSingleObject(signal, delegate { app.Dispatcher.BeginInvoke(new Action(ShowSettings)); }, null, -1, false);
                if (first)
                {
                    try { Config.Save(); } catch (Exception ex) { Notify("Настройки не сохраняются", ex.Message); }
                    ShowSettings();
                }
                RemindCard.Watch(); Auto.Start(); GrokPipe.Serve(); var no = HotKeys.Apply(overlay.Handle); if (no.Count > 0) Notify("Занято другой программой", string.Join(", ", no.Select(c => c.Name)) + ". Кольцо можно открыть другим способом."); Link.Begin(app.Dispatcher);
                if (args.Contains("--settings")) app.Dispatcher.BeginInvoke(new Action(ShowSettings));
                if (args.Contains("--code")) app.Dispatcher.BeginInvoke(new Action(ShowCode));
                app.Run();
                Rec.End(); Terms.End(); mouse.Stop(); wait.Unregister(null); Link.End();
                tray.Visible = false; tray.Dispose();
            }
            if (again) using (Process.Start(new ProcessStartInfo(Config.Exe, "--settings") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Config.Exe) })) { }
            if (swap.HasValue) Repo.Swap(swap.Value); // только теперь: новая версия должна увидеть, что прежняя закрылась
        }
    }
}
