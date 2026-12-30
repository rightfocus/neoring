// Голосовые команды. Речь превращает в текст голосовой ввод Windows (Win+H), а здесь текст превращается в действие.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace NeoRing
{
    class Command
    {
        public string Name; public Action Run;
        public bool Free; // в конце вольный текст: ждём дольше, вдруг человек ещё говорит
        const string Open = "открой|открыть|открывай|запусти|запустить|покажи|показать|зайди на|зайди в|перейди на|перейди в";
        // Действия кольца, которые узнаём по словам. Порядок важен: «следующий трек» раньше просто музыки.
        static readonly string[][] Words = {
            new[]{"next", @"следующ\w* (трек|песн|композиц)|(трек|песн)\w* дальше|переключи (трек|песн|музык)"},
            new[]{"memory", @"\bпамят"},
            new[]{"shot", @"скриншот|скрин\b|снимок экрана"},
            new[]{"record", @"запи[сш]\w* (весь |мой )?экран"},
            new[]{"clip", @"\bбуфер"},
            new[]{"desktop", @"рабоч\w* стол|сверни вс"},
            new[]{"lock", @"заблокир|блокировк"},
            new[]{"life", @"улучш\w* (свою )?жизнь"},
            new[]{"draw", @"\bрисова|\bпорисова|\bрисовалк"},
            new[]{"text", @"текстов\w* документ|нов\w* документ"},
            new[]{"notes", @"\bзаметк"},
            new[]{"guide", @"что дальше|что делать|подскажи"},
            new[]{"server", @"\bсервер"},
            new[]{"webcam", @"веб-? ?камер|камер\w* телефон"},
            new[]{"photo", @"\bфото|\bкамер|сфотограф"},
            new[]{"remind", @"\bнапоминани"},
            new[]{"templates", @"\bшаблон"},
            new[]{"claude", @"\b(клод|клауд|claude) ?(код|code)|сесси\w* (клод|клауд|claude)"},
            new[]{"cursor", @"\b(курсор|cursor)\b"},
            new[]{"grok", @"\b(грок|grok) ?(билд|build)|сесси\w* (грок|grok)"},
            new[]{"money", @"\bсбережен|\bрасход|\bдоход|\bбюджет"},
            new[]{"act", @"выполни\w* действ"},
            new[]{"studio", @"\bстуди|\bсеквен[сз]ор|запис\w* (вокал|песн)"},
            new[]{"piano", @"\bпианино|\bмелоди"},
            new[]{"crypto", @"\bкрипт|\bбиткоин|\bбиткойн"},
            new[]{"board", @"\bтаск|\bтрекер|\b(мои|список|доск\w*) задач"},
            new[]{"sounds", @"генераци\w* звук|\bозвуч"},
            new[]{"games", @"\bсозда\w* игр|\bсдела\w* игр|libgdx"},
            new[]{"console", @"\bконсол|\bтерминал|\bпавершел|powershell"},
            new[]{"meds", @"\bмедикамент|\bлекарств|\bтаблет"},
            new[]{"feel", @"\bсамочувств"},
            new[]{"map", @"карт\w* жизни"},
            new[]{"tuner", @"\bтюнер|настро\w* гитар"},
            new[]{"browser", @"\bбраузер|\bинтернет"},
            new[]{"widget", @"\bокошк\w* (с|для) программ|\bвиджет"},
            new[]{"glovo", @"\b[гґ]лово|\bтраты на продукт"},
            new[]{"tennis", @"\bтеннис|\bпинг ?понг"},
            new[]{"player", @"\bплеер|что (сейчас )?играет"},
            new[]{"music", @"\bмузык|\bпауз"},
        };
        static readonly string[][] Sites = {
            new[]{"ютуб","https://www.youtube.com/"}, new[]{"youtube","https://www.youtube.com/"}, new[]{"почт","https://mail.google.com/"}, new[]{"гугл","https://www.google.com/"},
            new[]{"переводчик","https://translate.google.com/"}, new[]{"карт","https://www.google.com/maps"}
        };
        static string Norm(string s) { return Regex.Replace(Regex.Replace(s.ToLowerInvariant().Replace('ё', 'е'), @"[,!?«»""…:;]|\.(?=\s|$)", " "), @"\s+", " ").Trim(); }
        // «Музыку» и «Музыка» — одно и то же: сравниваем без окончаний.
        static string Stem(string s) { return string.Join(" ", Norm(s).Split(' ').Select(w => w.Length > 3 ? Regex.Replace(w, "[аяоеуюыийь]{1,2}$", "") : w)); }
        static bool Same(string a, string b) { return a.Length > 0 && Stem(a) == Stem(b); }
        static Command Make(string name, Action run, bool free = false) { return new Command { Name = name, Run = run, Free = free }; }
        static Command Do(Item i) { return Make(i.Name.Length > 0 ? i.Name : Config.Hint(i), delegate { Actions.Run(i); }).Beside(Overlay.IsSide(i.Type)); }
        // Команда открывает окно NeoRing: кольцо остаётся рядом с ним. Перед остальными кольцо уходит.
        public bool Stay; Command Beside(bool on) { Stay = on; return this; }
        static Command Side(string name, Action run, bool free = false) { return Make(name, run, free).Beside(true); }
        static void Press(byte key, int times) { for (int i = 0; i < times; i++) Native.Keys(key); }

        // Возвращает null, если команда незнакома.
        public static Command Find(string said, List<Item> items, List<Space> spaces)
        {
            said = Regex.Replace(said.Trim(), @"^((эй|ну|слушай|пожалуйста|джарвис|нео)[\s,]+)+", "", RegexOptions.IgnoreCase);
            var m = Regex.Match(said, @"^спроси(ть)?[\s,:]+((у\s+)?(ии|клода?|грока?|claude|grok)[\s,:]+)?(.+)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (m.Success) { string q = m.Groups[5].Value.Trim(); return Side("Спросить ИИ: " + q, delegate { App.AskAi(q, null); }, true); }
            m = Regex.Match(said, @"^(найди|найти|поищи|загугли|погугли)\s+((в\s+)?(интернете|гугле|google)\s+)?(.+)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (m.Success) { string q = m.Groups[5].Value.Trim().TrimEnd('.', '?', '!'); if (q.Length > 0) return Make("Найти в интернете: " + q, delegate { Actions.Start("https://www.google.com/search?q=" + Uri.EscapeDataString(q), ""); }, true); }

            if (Regex.IsMatch(said, @"^(напомни|(поставь|создай|добавь) напоминание)", RegexOptions.IgnoreCase))
            {
                Phrase p = Phrase.Parse(said, DateTime.Now); if (!p.At.HasValue || p.Text.Length == 0) return Side("Когда и о чём напомнить?", delegate { App.ShowReminders(p.Text); }, true);
                return Make("Напомню " + (p.Repeat.Length > 0 ? Phrase.SayRepeat(p.Repeat, p.At.Value) + ", первый раз " : "") + Phrase.Say(p.At.Value, DateTime.Now) + ": " + p.Text, delegate { ReminderStore.Add(p.Text, p.At.Value, p.Repeat); App.Notify("Напомню " + Phrase.Say(p.At.Value, DateTime.Now), p.Text); }, true);
            }

            string t = Norm(said); if (t.Length == 0) return null;
            // Длинная речь и «не надо…» — не команда.
            if (t.Split(' ').Length > 6 || Regex.IsMatch(t, @"\bне\b")) return null;
            if (Regex.IsMatch(t, "^(отмена|отмени|закрой|закрыть|стоп|хватит)$")) return Make("Отмена", delegate { });
            if (Regex.IsMatch(t, @"^(измени|изменить|улучши|доработай|поменяй) (нео ?ринг|программу|приложение|код)")) return Side("Изменить NeoRing", App.ShowCode);
            if (Regex.IsMatch(t, @"(созда|нов)\w* (нов\w* )?(рабоч\w* )?област")) return Side("Новая рабочая область", App.NewSpace);

            string rest = Regex.Replace(t, "^(" + Open + ") ", ""); bool open = rest != t;
            string area = Regex.Replace(rest, @"^(рабоч\w* )?област\w* ", ""); bool named = area != rest;
            string talk = Regex.Replace(rest, @"^чат\w* (област\w* )?", ""); Space room = talk == rest ? null : spaces.FirstOrDefault(x => Same(x.Name, talk));
            if (room != null) return Side("Чат области «" + room.Name + "»", delegate { App.ShowRoom(room); });
            string plan = Regex.Replace(rest, @"^(выполни |включи )?шаблон\w* ", "");
            if (plan != rest)
            {
                List<Template> known; try { known = TemplateStore.Load(); } catch (Exception) { known = new List<Template>(); }
                Template job = known.FirstOrDefault(x => Same(x.Name, plan)); if (job != null) return Make("Шаблон «" + job.Name + "»", delegate { string bad = Runner.Run(job); if (bad != null) App.Notify("Шаблон не запустился", bad); });
            }
            Space s = spaces.FirstOrDefault(x => Same(x.Name, area));
            if (s != null && (open || named)) return Make("Область «" + s.Name + "»", s.Open);
            string bare = Regex.Replace(rest, "^(включи|включить|сделай|сделать|нажми) ", "");
            Item it = items.FirstOrDefault(x => x.Type != "none" && x.Type != "voice" && x.Type != "volume" && Same(x.Name, bare));
            if (it != null) return Do(it);
            if (Regex.IsMatch(t, @"громче\b|прибавь (звук|громкость)")) return Make("Громче", delegate { Press(0xAF, 5); });
            if (Regex.IsMatch(t, @"тише\b|убавь (звук|громкость)")) return Make("Тише", delegate { Press(0xAE, 5); });
            if (Regex.IsMatch(t, @"без звука|(выключи|включи|убери|верни) звук")) return Make("Звук выкл/вкл", delegate { Press(0xAD, 1); });
            foreach (var w in Words) if (Regex.IsMatch(t, w[1])) return Do(items.FirstOrDefault(x => x.Type == w[0]) ?? new Item("\uE720", Config.Types.First(x => x[0] == w[0])[2], w[0], ""));
            if (Regex.IsMatch(t, @"\bнастройк")) return Side("Настройки", App.ShowSettings);
            if (Regex.IsMatch(t, @"\bпапк|проводник")) return Make("Папки", delegate { Actions.Open("explorer.exe"); });
            if (s != null) return Make("Область «" + s.Name + "»", s.Open);
            if (open)
            {
                string url = Space.Url(rest) ?? Sites.Where(x => rest.Split(' ').Length <= 2 && rest.StartsWith(x[0])).Select(x => x[1]).FirstOrDefault();
                if (url != null) return Make("Открыть " + rest, delegate { Actions.Start(url, ""); });
            }
            return null;
        }
    }

    class VoiceWindow : NeoWindow
    {
        protected override void Away() { Close(); } // микрофон не остаётся включённым
        readonly TextBox heard = new TextBox { Height = 52, FontSize = 18, Padding = new Thickness(12, 0, 12, 0), MaxLength = 1000 };
        readonly TextBlock state = Plate(new TextBlock { FontSize = 15, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left });
        readonly Button mic = new Button { Content = "\uE720", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 22, Width = 60, Height = 52, Padding = new Thickness(0), Margin = new Thickness(8, 0, 0, 0), ToolTip = "Слушать ещё раз", Foreground = Brushes.White, Background = new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)), BorderBrush = new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8)) };
        readonly Button ai = new Button { Content = "Спросить об этом ИИ", Height = 36, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
        readonly DispatcherTimer pause = new DispatcherTimer(); // человек договорил
        const string Hello = "Говорите. Команда выполнится сама, когда вы замолчите.";
        List<Space> spaces = new List<Space>(); Command found; bool done;

        public VoiceWindow() : base("Голос", false)
        {
            SizeToContent = SizeToContent.WidthAndHeight; Topmost = true;
            System.Windows.Automation.AutomationProperties.SetName(heard, "Что услышано"); System.Windows.Automation.AutomationProperties.SetName(mic, "Слушать ещё раз");
            try { spaces = SpaceStore.Load(); } catch (Exception) { } // без областей остальные команды всё равно работают
            var row = new DockPanel(); DockPanel.SetDock(mic, Dock.Right); row.Children.Add(mic); row.Children.Add(heard);
            var p = new StackPanel { Width = 520, Margin = new Thickness(0, 6, 0, 4) }; p.Children.Add(row); p.Children.Add(state); p.Children.Add(ai);
            p.Children.Add(Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, LineHeight = 20, Margin = new Thickness(0, 12, 0, 0), Text = "Например: «открой заметки», «сделай скриншот», «громче», «следующий трек», «найди рецепт борща», «открой ютуб», «создай рабочую область», «спроси, что приготовить на ужин»." }));
            p.Children.Add(Plate(new TextBlock { FontSize = 12, Opacity = .8, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Text = "Речь распознаёт голосовой ввод Windows, для этого он отправляет её в Microsoft." }));
            Body = p; state.Text = Hello;

            heard.TextChanged += delegate { Heard(); };
            pause.Tick += delegate { pause.Stop(); if (found != null) Do(found); else Unknown(); };
            mic.Click += delegate { Listen(); };
            ai.Click += delegate { string q = heard.Text.Trim(); if (q.Length > 0) Do(new Command { Name = "Спросить ИИ", Stay = true, Run = delegate { App.AskAi(q, null); } }); };
            Closed += delegate { pause.Stop(); };
            Loaded += delegate { if (ShowActivated) Listen(); };
            PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter && heard.IsKeyboardFocused) { e.Handled = true; pause.Stop(); if (found != null) Do(found); else if (heard.Text.Trim().Length > 0) Unknown(); }
            };
        }
        // Включает голосовой ввод Windows в поле этого окна.
        public void Listen()
        {
            pause.Stop(); heard.Clear(); state.Text = Hello; Dictate(this, heard, () => done);
        }
        // Голосовой ввод Windows в любое поле NeoRing. off: диктовка уже не нужна.
        public static void Dictate(Window w, TextBox box, Func<bool> off)
        {
            w.Activate(); box.Focus();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            t.Tick += delegate
            {
                t.Stop(); if (off() || !w.IsActive) return; // окно уже не впереди: чужой программе диктовку не включаем
                box.Focus();
                try
                {
                    var im = InputLanguageManager.Current; var ru = im.AvailableInputLanguages == null ? null : im.AvailableInputLanguages.Cast<System.Globalization.CultureInfo>().FirstOrDefault(x => x.TwoLetterISOLanguageName == "ru");
                    if (ru != null) im.CurrentInputLanguage = ru; // голосовой ввод слушает на языке клавиатуры
                }
                catch (Exception) { }
                Native.Keys(0x5B, 0x48);
            };
            t.Start();
        }
        void Heard()
        {
            pause.Stop(); ai.Visibility = Visibility.Collapsed; found = null;
            if (done) return;
            if (heard.Text.Trim().Length == 0) { state.Text = Hello; return; }
            found = Command.Find(heard.Text, Config.Items, spaces);
            state.Text = found == null ? "Слушаю…" : found.Name;
            pause.Interval = TimeSpan.FromMilliseconds(found == null || found.Free ? 2500 : 1200); pause.Start();
        }
        void Unknown() { state.Text = "Такой команды я не знаю. Скажите иначе: нажмите микрофон. Или передайте это ИИ."; ai.Visibility = Visibility.Visible; }
        void Do(Command c)
        {
            if (done) return;
            done = true; pause.Stop(); Close();
            // Сначала окно исчезает, а клавиатура возвращается прежней программе: важно для скриншота и буфера.
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            t.Tick += delegate { t.Stop(); try { if (c.Stay) App.Beside(c.Run); else App.Clear(c.Run); } catch (Exception ex) { App.Notify("Не получилось: " + c.Name, ex.Message); } };
            t.Start();
        }
    }
}