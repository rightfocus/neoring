// Окно «Звуки игры»: какой файл звучит у объектов, в игре и в меню.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace NeoRing
{
    class GameSoundsWindow : NeoWindow
    {
        static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } }
        public static Func<string, double, Action, Action> Listen = ThroughPlayer;

        static bool mute; // Windows не смогла проиграть файл

        readonly Game g;
        readonly SoundPlan plan;
        readonly StackPanel music = new StackPanel();
        readonly StackPanel objs = new StackPanel();
        readonly TextBox fresh = new TextBox { Height = 32, MaxLength = 40, VerticalContentAlignment = VerticalAlignment.Center };
        readonly TextBlock say = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left });
        Button ask;
        DispatcherTimer wait;
        Action hearStop;
        Button hearBtn;
        string hearTitle;
        int token;
        bool gone;
        bool busy;

        static TextBlock Word(string s) { return new TextBlock { Text = s, FontSize = 12, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) }; }
        static string Head(string s) { return (s ?? "").Replace("_", "__"); }
        static string Percent(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v) || v < 0) v = 0;
            if (v > 1) v = 1;
            return ((int)Math.Round(v * 100, MidpointRounding.AwayFromZero)).ToString() + "%";
        }
        static Action ThroughPlayer(string path, double volume, Action ended)
        {
            var mp = new MediaPlayer();
            bool shut = false;
            Action stop = delegate
            {
                if (shut) return;
                shut = true;
                try { mp.Close(); }
                catch (Exception) { }
            };
            mp.MediaEnded += delegate { if (ended != null) ended(); };
            mp.MediaFailed += delegate { mute = true; if (ended != null) ended(); };
            double vol = volume;
            if (double.IsNaN(vol) || vol < 0) vol = 0;
            if (vol > 1) vol = 1;
            try
            {
                mp.Open(new Uri(path, UriKind.Absolute));
                mp.Volume = vol;
                mp.Play();
            }
            catch (Exception)
            {
                stop();
                throw;
            }
            return stop;
        }

        public GameSoundsWindow(Game game) : base("Звуки игры", true)
        {
            g = game;
            plan = GameSounds.Load(g);
            if (plan == null) plan = new SoundPlan();
            if (plan.Music == null) plan.Music = new SoundUse { File = "", Volume = .6 };
            if (plan.Menu == null) plan.Menu = new SoundUse { File = "", Volume = .6 };
            if (plan.Objects == null) plan.Objects = new List<SoundUse>();
            Width = 600;
            Height = 680;
            MinWidth = 460;
            MinHeight = 400;
            AutomationProperties.SetName(fresh, "Название нового объекта");
            var add = new Button { Content = "+ Объект", Height = 32, MinWidth = 110, Margin = new Thickness(8, 0, 0, 0) };
            AutomationProperties.SetName(add, "Добавить объект");
            add.Click += delegate { AddObject(); };
            var addLine = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(add, Dock.Right);
            addLine.Children.Add(add);
            addLine.Children.Add(fresh);
            ask = new Button { Content = "Вставить в игру с ИИ", Height = 34, Margin = new Thickness(0, 8, 0, 6), HorizontalAlignment = HorizontalAlignment.Stretch, ToolTip = "Попросить ИИ этой игры включить звуки ваших новых объектов" };
            AutomationProperties.SetName(ask, "Вставить в игру с ИИ");
            ask.Click += delegate { AskAi(); };
            var root = new StackPanel();
            foreach (UIElement e in new UIElement[] { Word("Звуки для игры «" + (g.Name ?? "") + "»"), Word("Музыка"), music, Word("Звуки объектов"), objs, Word("Название нового объекта"), addLine }) root.Children.Add(e);
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = root, Focusable = false };
            var body = new DockPanel();
            DockPanel.SetDock(say, Dock.Bottom);
            body.Children.Add(say);
            DockPanel.SetDock(ask, Dock.Bottom);
            body.Children.Add(ask);
            body.Children.Add(scroll);
            Body = body;
            Fill();
            say.Text = "Сохраняется сразу";
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            gone = true;
            StopHear();
            if (wait != null && wait.IsEnabled) Save();
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            gone = true;
            StopHear();
            base.OnClosed(e);
        }

        void Later()
        {
            if (wait == null)
            {
                wait = new DispatcherTimer();
                wait.Interval = TimeSpan.FromMilliseconds(400);
                wait.Tick += delegate { if (wait != null) wait.Stop(); if (!gone) Save(); };
            }
            wait.Stop();
            wait.Start();
        }

        void Save()
        {
            if (wait != null) wait.Stop();
            try
            {
                GameSounds.Save(g, plan);
                if (!gone) say.Text = "Сохранено";
            }
            catch (Exception ex)
            {
                try { say.Text = "Не сохранилось: " + ex.Message; }
                catch (Exception) { }
            }
        }

        void AddObject()
        {
            if (busy || gone) return;
            string name = fresh.Text == null ? "" : fresh.Text.Trim();
            if (name.Length == 0) { say.Text = "Введите название объекта"; return; }
            if (plan.Objects == null) plan.Objects = new List<SoundUse>();
            if (plan.Objects.Count >= 40) { say.Text = "Больше 40 объектов добавить нельзя"; return; }
            string id;
            try { id = GameSounds.NewId(plan, name); }
            catch (Exception ex) { say.Text = ex.Message; return; }
            plan.Objects.Add(new SoundUse { Own = true, Volume = .6, File = "", Id = id, Name = name });
            fresh.Text = "";
            Fill();
            Save();
        }

        void Fill()
        {
            StopHear();
            music.Children.Clear();
            objs.Children.Clear();
            if (plan.Music != null) Line(music, plan.Music, "Основной трек");
            if (plan.Menu != null) Line(music, plan.Menu, "Трек меню");
            if (plan.Objects == null) return;
            foreach (SoundUse x in plan.Objects)
            {
                SoundUse o = x;
                if (o == null) continue;
                string title = o.Name;
                if (string.IsNullOrEmpty(title)) title = "Объект";
                Line(objs, o, title);
            }
        }

        void Line(StackPanel host, SoundUse u, string title)
        {
            bool has = !string.IsNullOrEmpty(u.File);
            string leaf = "";
            if (has)
            {
                leaf = Path.GetFileName(u.File);
                if (string.IsNullOrEmpty(leaf)) leaf = u.File;
            }
            string shown = has ? leaf : "Выбрать";
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.8, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
            var cap = new TextBlock { Text = title, Foreground = Brushes.White, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), ToolTip = title };
            Grid.SetColumn(cap, 0);
            grid.Children.Add(cap);
            var play = new Button { Content = "▶", Width = 36, Height = 32, Padding = new Thickness(0), Margin = new Thickness(0, 0, 4, 0), IsEnabled = has };
            AutomationProperties.SetName(play, "Слушать " + title);
            play.Click += delegate { Hear(u, play, title); };
            Grid.SetColumn(play, 1);
            grid.Children.Add(play);
            var fileText = new TextBlock { Text = shown, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, VerticalAlignment = VerticalAlignment.Center };
            var choose = new Button { Content = new Grid { Children = { fileText } }, Height = 32, MinWidth = 72, Margin = new Thickness(0, 0, 4, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(8, 0, 8, 0) };
            if (has)
            {
                fileText.ToolTip = leaf;
                choose.ToolTip = leaf;
            }
            AutomationProperties.SetName(choose, "Выбрать звук " + title);
            choose.Click += delegate { OpenMenu(u, choose); };
            Grid.SetColumn(choose, 2);
            grid.Children.Add(choose);
            double start = u.Volume;
            if (double.IsNaN(start) || double.IsInfinity(start) || start < 0) start = 0;
            if (start > 1) start = 1;
            var slider = new Slider { Minimum = 0, Maximum = 1, Width = 74, Value = start, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 4, 0), IsMoveToPointEnabled = true };
            AutomationProperties.SetName(slider, "Громкость " + title);
            var pct = new TextBlock { Text = Percent(start), Width = 44, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Foreground = Dim, FontSize = 12 };
            slider.ValueChanged += delegate
            {
                u.Volume = slider.Value;
                pct.Text = Percent(u.Volume);
                AutomationProperties.SetName(slider, "Громкость " + title);
                Later();
            };
            Grid.SetColumn(slider, 3);
            grid.Children.Add(slider);
            Grid.SetColumn(pct, 4);
            grid.Children.Add(pct);
            if (u.Own)
            {
                var del = new Button { Content = "Удалить", Height = 32, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(6, 0, 6, 0), FontSize = 13 };
                AutomationProperties.SetName(del, "Удалить " + title);
                del.Click += delegate
                {
                    if (plan.Objects != null) plan.Objects.Remove(u);
                    Fill();
                    Save();
                };
                Grid.SetColumn(del, 5);
                grid.Children.Add(del);
            }
            else if (has)
            {
                var clear = new Button { Content = "Убрать", Height = 32, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(6, 0, 6, 0), FontSize = 13 };
                AutomationProperties.SetName(clear, "Убрать звук " + title);
                clear.Click += delegate { u.File = ""; Fill(); Save(); };
                Grid.SetColumn(clear, 5);
                grid.Children.Add(clear);
            }
            host.Children.Add(grid);
        }

        void OpenMenu(SoundUse u, Button choose)
        {
            if (busy || gone) return;
            var menu = new ContextMenu { PlacementTarget = choose, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            var disk = new MenuItem { Header = Head("Файл с компьютера…") };
            disk.Click += delegate
            {
                if (busy || gone) return;
                try
                {
                    var dlg = new OpenFileDialog();
                    dlg.Filter = GameSounds.Filter;
                    bool? ok = dlg.ShowDialog(this);
                    if (ok == true && !gone) TakeFile(u, choose, dlg.FileName);
                }
                catch (Exception ex)
                {
                    if (!gone) say.Text = ex.Message;
                }
            };
            menu.Items.Add(disk);
            var make = new MenuItem { Header = "Создать голос или эффект…" };
            make.Click += delegate { App.ShowGameSpeech(g); };
            menu.Items.Add(make);
            List<string> have = null;
            try { have = GameSounds.Ready(g); }
            catch (Exception ex) { if (!gone) say.Text = ex.Message; }
            if (have != null)
            {
                int n = 0;
                foreach (string raw in have)
                {
                    if (n >= 30) break;
                    if (string.IsNullOrEmpty(raw)) continue;
                    string path = raw;
                    n++;
                    var item = new MenuItem { Header = Head(path) };
                    item.Click += delegate { if (!busy && !gone) TakeFile(u, choose, path); };
                    menu.Items.Add(item);
                }
            }
            choose.ContextMenu = menu;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                if (gone) return;
                menu.PlacementTarget = choose;
                menu.IsOpen = true;
            }));
        }

        async void TakeFile(SoundUse u, Button choose, string file)
        {
            if (busy || gone) return;
            busy = true;
            choose.IsEnabled = false;
            if (ask != null) ask.IsEnabled = false;
            say.Text = "Готовлю звук…";
            try
            {
                Func<string> work = delegate { return GameSounds.Take(g, file); };
                string rel = await Task.Run(work);
                if (gone) return;
                u.File = rel ?? "";
                Save();
                Fill();
            }
            catch (Exception ex)
            {
                if (gone) return;
                say.Text = string.IsNullOrEmpty(ex.Message) ? "Не получилось" : ex.Message;
                try { choose.IsEnabled = true; }
                catch (Exception) { }
            }
            finally
            {
                busy = false;
                if (!gone && ask != null)
                {
                    try { ask.IsEnabled = true; }
                    catch (Exception) { }
                }
            }
        }

        async void AskAi()
        {
            if (busy || gone || ask == null) return;
            busy = true;
            ask.IsEnabled = false;
            say.Text = "Передаю просьбу…";
            try
            {
                Action work = delegate { GameSounds.Ask(g); };
                await Task.Run(work);
                if (gone) return;
                say.Text = "Просьба передана. Когда ИИ закончит, нажмите «Играть»";
            }
            catch (Exception ex)
            {
                if (gone) return;
                say.Text = string.IsNullOrEmpty(ex.Message) ? "Не получилось" : ex.Message;
            }
            finally
            {
                busy = false;
                if (!gone && ask != null)
                {
                    try { ask.IsEnabled = true; }
                    catch (Exception) { }
                }
            }
        }

        void Hear(SoundUse u, Button play, string title)
        {
            if (gone) return;
            if (hearBtn == play)
            {
                StopHear();
                return;
            }
            if (string.IsNullOrEmpty(u.File)) return;
            string full;
            try { full = GameSounds.FullOf(g, u.File); }
            catch (Exception ex) { say.Text = ex.Message; return; }
            if (Listen == null) { say.Text = "Нечем слушать"; return; }
            StopHear();
            mute = false;
            int mine = token;
            double vol = u.Volume;
            if (double.IsNaN(vol) || vol < 0) vol = 0;
            if (vol > 1) vol = 1;
            play.Content = "■";
            AutomationProperties.SetName(play, "Остановить " + title);
            hearBtn = play;
            hearTitle = title;
            try
            {
                hearStop = Listen(full, vol, delegate
                {
                    try
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (gone || token != mine) return;
                            StopHear();
                            if (mute) say.Text = "Windows не проигрывает этот файл. В самой игре он может звучать";
                        }));
                    }
                    catch (Exception) { }
                });
            }
            catch (Exception ex)
            {
                hearStop = null;
                hearBtn = null;
                hearTitle = null;
                play.Content = "▶";
                AutomationProperties.SetName(play, "Слушать " + title);
                if (!gone) say.Text = ex.Message;
            }
        }

        void StopHear()
        {
            token++;
            Action s = hearStop;
            Button b = hearBtn;
            string t = hearTitle;
            hearStop = null;
            hearBtn = null;
            hearTitle = null;
            if (s != null)
            {
                try { s(); }
                catch (Exception) { }
            }
            if (gone || b == null) return;
            b.Content = "▶";
            if (!string.IsNullOrEmpty(t)) AutomationProperties.SetName(b, "Слушать " + t);
        }
    }
}
