// Пакет задач в сессии NeoRing: пункты копятся, их можно править и переставлять, а к ИИ они уходят одним сообщением.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace NeoRing
{
    // Карточка: пункт пришёл из таск трекера; пусто: написан здесь.
    class PilePart { public string Id { get; set; } public string Card { get; set; } public string Text { get; set; } public PilePart() { Id = Guid.NewGuid().ToString("N"); Card = Text = ""; } }
    class Pile { public string Id, Title, Intro, Mode, Who; public bool Busy; public List<PilePart> Parts; }

    static class PileCards
    {
        // Каждая карточка отдельным пунктом, с текстом записи памяти, если карточка из неё. Порядок как на доске.
        public static List<PilePart> Of(IEnumerable<string> ids)
        {
            var want = new HashSet<string>(ids); return BoardStore.Load().Where(c => want.Contains(c.Id)).Select(c => new PilePart { Card = c.Id, Text = HandoffWindow.Compose(new List<Card> { c }).Replace("\r\n", "\n") }).Where(p => p.Text.Length > 0).ToList();
        }
    }

    class PileWindow : NeoWindow
    {
        static Brush Deep { get { return new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); } }
        readonly string id; readonly StackPanel list = new StackPanel(); string[][] modes, whos; bool closed, loading, sending, filling; string sign = "";
        readonly Dictionary<string, TextBox> boxes = new Dictionary<string, TextBox>(); readonly Dictionary<string, string> dirty = new Dictionary<string, string>(); // что ещё не записано
        readonly TextBox intro = Box("Общее задание: что сделать со всеми пунктами", 76); readonly ComboBox mode = new ComboBox { Width = 224, Margin = new Thickness(0, 0, 8, 8), ToolTip = "Что можно делать без вопросов" }, who = new ComboBox { Width = 170, Margin = new Thickness(0, 0, 8, 8), ToolTip = "Кто отвечает" };
        readonly CheckBox shift = new CheckBox { Content = "Перенести задачи в «Делаю»", IsChecked = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 8) }; readonly Button go = new Button { Content = "Отправить пакет", Foreground = Brushes.White, Background = Deep };
        readonly TextBlock status = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) }); readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) }; int beat;
        public bool Sent;

        static TextBox Box(string name, double h) { var t = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = double.NaN, MinHeight = h, MaxHeight = 170, MaxLength = 20000, VerticalContentAlignment = VerticalAlignment.Stretch, Padding = new Thickness(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, ToolTip = name }; AutomationProperties.SetName(t, name); return t; }
        static Button Small(string s, string name, Action a) { var b = new Button { Content = s, Width = 36, Height = 34, Padding = new Thickness(0), Margin = new Thickness(6, 0, 0, 0), ToolTip = name }; AutomationProperties.SetName(b, name); b.Click += delegate { a(); }; return b; }

        public PileWindow(string id) : base("Пакет задач", true)
        {
            this.id = id; Width = 700; Height = 720; MinWidth = 480; MinHeight = 480; ShowInTaskbar = false; AutomationProperties.SetName(mode, "Что можно делать без вопросов"); AutomationProperties.SetName(who, "Кто отвечает");
            modes = Kit.Mix.Modes; whos = Kit.Mix.Choices().ToArray(); foreach (var m in modes) mode.Items.Add(m[1]); foreach (var w in whos) who.Items.Add(w[1]);
            var top = new StackPanel(); top.Children.Add(new TextBlock { Text = "Общее задание для всех пунктов", Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 6) }); top.Children.Add(intro); intro.Margin = new Thickness(0, 0, 0, 10); intro.TextChanged += delegate { if (!filling) dirty[""] = intro.Text; };
            var low = new StackPanel(); low.Children.Add(status); var opts = new WrapPanel(); opts.Children.Add(mode); opts.Children.Add(who); opts.Children.Add(shift); low.Children.Add(opts);
            var row = new WrapPanel(); var plus = new Button { Content = "＋ Свой пункт", Margin = new Thickness(8, 0, 0, 0) }; var copy = new Button { Content = "Скопировать весь текст", Margin = new Thickness(8, 0, 0, 0) }; row.Children.Add(go); row.Children.Add(plus); row.Children.Add(copy); low.Children.Add(row);
            var p = new DockPanel(); DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(low, Dock.Bottom); p.Children.Add(top); p.Children.Add(low); p.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 0, 0, 10) }); Body = p;
            plus.Click += delegate { Try(delegate { Save(); var x = new PilePart(); Kit.Mix.PilePut(id, new List<PilePart> { x }); Fill(); TextBox b; if (boxes.TryGetValue(x.Id, out b)) { b.BringIntoView(); b.Focus(); } }); };
            copy.Click += delegate { Try(delegate { Save(); string t = Kit.Mix.PileText(id); if (t.Length == 0) { status.Text = "Пакет пока пуст"; return; } HandoffWindow.Copy(t); status.Text = "Весь текст скопирован"; }); };
            go.Click += delegate { Send(); }; Fill(); Pile was = Kit.Mix.PileOf(id); mode.SelectedIndex = Math.Max(0, Array.FindIndex(modes, m => m[0] == was.Mode)); who.SelectedIndex = Math.Max(0, Array.FindIndex(whos, w => w[0] == was.Who));
            tick.Tick += delegate { Try(delegate { if (sending) return; Save(); if (++beat % 3 == 0) Fill(); }); }; tick.Start();
            Closing += delegate { Try(Save); }; Closed += delegate { closed = true; tick.Stop(); };
        }
        void Try(Action a) { try { a(); } catch (Exception ex) { if (!closed) status.Text = ex.Message; } }
        // Пишем на диск вскоре после правки, а не по кнопке.
        void Save() { foreach (var d in dirty.ToList()) { if (d.Key == "") Kit.Mix.PileIntro(id, d.Value); else Kit.Mix.PileSet(id, d.Key, d.Value); string v; if (dirty.TryGetValue(d.Key, out v) && v == d.Value) dirty.Remove(d.Key); } }
        // Пакет могли изменить с телефона. Поле, в котором сейчас пишут, не трогаем.
        void Fill()
        {
            Pile x = Kit.Mix.PileOf(id); if (dirty.Count > 0) return; string z = string.Join("|", x.Parts.Select(p => p.Id)); filling = true;
            try
            {
                if (!intro.IsKeyboardFocusWithin && intro.Text.Replace("\r\n", "\n") != x.Intro) intro.Text = x.Intro;
                if (z != sign || list.Children.Count == 0)
                {
                    sign = z; list.Children.Clear(); boxes.Clear(); if (x.Parts.Count == 0) list.Children.Add(new TextBlock { Text = "Пока пусто. В таск трекере отметьте задачи, нажмите «Передать в сессию», выберите эту сессию и «Сложить в пакет». Или добавьте свой пункт.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, Margin = new Thickness(4) });
                    for (int i = 0; i < x.Parts.Count; i++)
                    {
                        PilePart p = x.Parts[i]; int n = i; string key = p.Id; var d = new DockPanel { Margin = new Thickness(0, 0, 8, 10) }; var side = new StackPanel(); DockPanel.SetDock(side, Dock.Right); var keys = new StackPanel { Orientation = Orientation.Horizontal };
                        keys.Children.Add(Small("↑", "Выше", delegate { Move(key, n - 1); })); keys.Children.Add(Small("↓", "Ниже", delegate { Move(key, n + 1); })); keys.Children.Add(Small("✕", "Убрать из пакета", delegate { Try(delegate { Save(); Kit.Mix.PileDrop(id, key); Fill(); }); })); side.Children.Add(keys);
                        d.Children.Add(side); var num = new TextBlock { Text = (i + 1) + ".", Foreground = Brushes.White, Width = 26, Margin = new Thickness(0, 8, 0, 0) }; DockPanel.SetDock(num, Dock.Left); d.Children.Add(num); TextBox b = Box("Пункт " + (i + 1), 38); b.Text = p.Text; b.TextChanged += delegate { if (!filling) dirty[key] = b.Text; }; boxes[key] = b; d.Children.Add(b); list.Children.Add(d);
                    }
                }
                else foreach (PilePart p in x.Parts) { TextBox b = boxes[p.Id]; if (!b.IsKeyboardFocusWithin && b.Text.Replace("\r\n", "\n") != p.Text) b.Text = p.Text; }
            }
            finally { filling = false; }
            go.IsEnabled = !sending; go.Content = x.Parts.Count == 0 ? "Отправить пакет" : "Отправить пакет: " + x.Parts.Count; if (status.Text.Length == 0) status.Text = "Сессия «" + x.Title + "»" + (x.Busy ? ". ИИ ещё отвечает: пакет подождёт и уйдёт сам" : "");
        }
        void Move(string part, int to) { Try(delegate { Save(); Kit.Mix.PileMove(id, part, to); Fill(); }); }
        async void Send()
        {
            if (sending || loading) return; string m = modes[Math.Max(0, mode.SelectedIndex)][0], w = whos[Math.Max(0, who.SelectedIndex)][0], bad = null, note = ""; bool move = shift.IsChecked == true; try { Save(); } catch (Exception ex) { status.Text = ex.Message; return; }
            sending = true; go.IsEnabled = false; status.Text = "Отправляю…"; try { await Task.Run(() => { note = Kit.Mix.PileSend(id, m, w, "", move); }); } catch (Exception ex) { bad = ex.Message; } sending = false; if (closed) return;
            if (bad != null) { go.IsEnabled = true; status.Text = "Не отправлено, пакет на месте: " + bad; return; } Sent = true; if (note.Length > 0) { status.Text = "Отправлено. " + note; Try(Fill); } else Close();
        }
    }
}
