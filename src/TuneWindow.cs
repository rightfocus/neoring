// «Настроить словами»: ИИ читает ручки плагинов дорожки и крутит нужные. Одним нажатием всё возвращается как было.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace NeoRing
{
    class TuneWindow : NeoWindow
    {
        public static Func<string, string, Action<Process>, string> Think = delegate(string who, string prompt, Action<Process> started) { Ai.Result r = Ai.Ask(prompt, started, PlugTune.Rules, null, who); if (!r.Ok) throw new InvalidOperationException(r.Text); return r.Text; };
        public readonly Track T; readonly Action changed; readonly TextBox wish = new TextBox { Height = 86, MaxLength = 1000, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(10, 8, 10, 8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        readonly ComboBox who = new ComboBox { Height = 34, Width = 110 }; readonly Button go = new Button { Content = "Настроить", Height = 34, MinWidth = 110, Margin = new Thickness(8, 0, 0, 0) }, back = new Button { Content = "Вернуть как было", Height = 34, Margin = new Thickness(8, 0, 0, 0), IsEnabled = false };
        readonly TextBlock say = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) }); bool closed, busy; Process asking; List<KeyValuePair<Plug, List<KeyValuePair<uint, double>>>> was;
        public TuneWindow(Track t, Action changed) : base("Настроить словами: " + t.Name, true)
        {
            T = t; this.changed = changed; Width = 520; Height = 400; MinWidth = 380; MinHeight = 320; WindowStartupLocation = WindowStartupLocation.CenterOwner; who.Items.Add("Grok"); who.Items.Add("Claude"); who.SelectedIndex = 0; AutomationProperties.SetName(who, "Кто настраивает"); AutomationProperties.SetName(wish, "Каким сделать звук");
            var hint = new TextBlock { Text = "Каким сделать звук? Например: теплее и ближе, рэп в духе Future, меньше эха", Foreground = Brushes.White, Opacity = .5, TextWrapping = TextWrapping.Wrap, FontSize = 13, IsHitTestVisible = false, Margin = new Thickness(12, 9, 12, 0), VerticalAlignment = VerticalAlignment.Top }; var box = new Grid(); box.Children.Add(wish); box.Children.Add(hint); Hint.Follow(hint, wish);
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; foreach (UIElement e in new UIElement[] { who, go, back }) row.Children.Add(e); var p = new StackPanel(); p.Children.Add(box); p.Children.Add(row); p.Children.Add(say); Body = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            say.Text = "ИИ получит названия плагинов и ручек с их значениями. Сам звук никуда не уходит"; go.Click += delegate { if (busy) Halt(); else Go(); }; back.Click += delegate { Back(); }; wish.PreviewKeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; if (!busy) Go(); } }; Loaded += delegate { wish.Focus(); }; Closed += delegate { closed = true; Halt(); };
        }
        void Halt() { busy = false; Process q = asking; if (q != null) try { q.Kill(); } catch (Exception) { } }
        async void Go()
        {
            string text = wish.Text.Trim(), kit = who.SelectedIndex == 1 ? "claude" : "grok"; if (text.Length == 0) { say.Text = "Напишите, каким должен стать звук"; return; } var l = T.Fx.All.Where(p => p.Error == null && !p.Row.Off).ToList(); if (l.Count == 0) { say.Text = "На дорожке нет включённых плагинов. Сначала добавьте плагин"; return; }
            busy = true; go.Content = "Остановить"; back.IsEnabled = false; wish.IsReadOnly = true; say.Text = "Читаю ручки плагинов…"; string end; List<KeyValuePair<Plug, List<KeyValuePair<uint, double>>>> before = new List<KeyValuePair<Plug, List<KeyValuePair<uint, double>>>>(); bool some = false;
            try
            {
                var chain = await Task.Run(() => l.Select(p => new TuneTarget { Plugin = PlugItem.Short(p.Row.Name), Knobs = PlugTune.Useful(p.Knobs(), 90) }).ToList()); if (busy) say.Text = (kit == "grok" ? "Grok" : "Claude") + " подбирает настройки…"; if (!busy) throw new OperationCanceledException();
                var a = await Task.Run(() => PlugTune.Read(Think(kit, PlugTune.Prompt(text, chain), p => { asking = p; if (!busy) try { p.Kill(); } catch (Exception) { } }), chain)); if (!busy) throw new OperationCanceledException();
                foreach (var g in a.Turns.GroupBy(x => x.Plugin)) { Plug p = l[g.Key]; if (!T.Fx.All.Contains(p)) continue; var old = g.Select(x => new KeyValuePair<uint, double>(x.Id, chain[g.Key].Knobs.First(k => k.Id == x.Id).Value)).ToList(); before.Add(new KeyValuePair<Plug, List<KeyValuePair<uint, double>>>(p, old)); var fresh = g.Select(x => new KeyValuePair<uint, double>(x.Id, x.Value)).ToList(); some = true; await Task.Run(delegate { p.Turn(fresh); p.Say("save"); }); }
                end = PlugTune.Say(a, chain);
            }
            catch (OperationCanceledException) { end = "Остановлено, настройки прежние"; } catch (Exception ex) { end = busy ? ex.Message : "Остановлено"; } finally { asking = null; }
            busy = false; if (some) { was = before; if (!closed) changed(); } if (closed) return; go.Content = "Настроить"; wish.IsReadOnly = false; back.IsEnabled = was != null; say.Text = end;
        }
        async void Back()
        {
            var l = was; if (l == null || busy) return; was = null; back.IsEnabled = false; go.IsEnabled = false; string end = "Настройки вернулись"; foreach (var x in l) { Plug p = x.Key; var v = x.Value; if (!T.Fx.All.Contains(p) || p.Error != null) continue; try { await Task.Run(delegate { p.Turn(v); p.Say("save"); }); } catch (Exception ex) { end = ex.Message; } } if (closed) return; go.IsEnabled = true; say.Text = end; changed();
        }
    }
}
