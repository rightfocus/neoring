// Меню игры из «Создания игр»: набор кнопок ставится одним нажатием, кнопки двигают мышью, а необычное действие описывают словами для ИИ.
// Надписи рисует NeoRing и кладёт картинками: в LibGDX нет русских букв. Показывает меню класс GameMenu.java, сама игра о нём может не знать.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace NeoRing
{
    class MenuKey { public string Id = "", Text = "", Do = "play", Wish = ""; public double X, Y, W = 560, H = 110; }
    class MenuPage { public string Title = "", Bg = ""; public double TitleX = 800, TitleY = 150; public List<MenuKey> Buttons = new List<MenuKey>(); }

    static class GameMenus
    {
        public const double W = 1600, H = 900; public const int Most = 12;
        public static readonly string[][] Acts = { new[] { "play", "Играть или продолжить" }, new[] { "again", "Начать заново" }, new[] { "more", "Настройки: звук и экран" }, new[] { "exit", "Выйти из игры" }, new[] { "own", "Своё действие" } };
        public static readonly string[] Kinds = { "Простое", "Обычное", "Полное" };
        public static MenuPage Kind(int n, string title)
        {
            string[][] l = { new[] { "play", "Играть" }, new[] { "again", "Начать заново" }, new[] { "more", "Настройки" }, new[] { "exit", "Выход" } }; var use = l.Where(x => n == 2 || x[0] == "play" || x[0] == "exit" || n == 1 && x[0] == "more").ToList(); var m = new MenuPage { Title = title };
            foreach (string[] x in use) m.Buttons.Add(new MenuKey { Id = "b" + (m.Buttons.Count + 1), Do = x[0], Text = x[1], X = 520, Y = 300 + m.Buttons.Count * 140 }); return m;
        }
        static string FileOf(Game g) { return Path.Combine(g.Dir, "assets", "menu.json"); }
        public static bool Has(Game g) { return File.Exists(FileOf(g)); }
        public static MenuPage Load(Game g) { if (!Has(g)) return null; try { var m = new JavaScriptSerializer().Deserialize<MenuPage>(File.ReadAllText(FileOf(g), Encoding.UTF8)); if (m != null && m.Buttons != null) return m; } catch (Exception) { } return null; }
        // Записать меню и нарисовать надписи. Вызывается из потока окна.
        public static void Save(Game g, MenuPage m)
        {
            if (m.Buttons.Count == 0) throw new InvalidOperationException("В меню нет ни одной кнопки."); if (m.Buttons.All(b => b.Do != "play")) throw new InvalidOperationException("Нужна кнопка с действием «Играть»: без неё игру не начать.");
            string dir = Path.Combine(g.Dir, "assets", "menu"); Directory.CreateDirectory(dir); foreach (MenuKey b in m.Buttons) Png(Face(b.Text, b.W, b.H, b.Do == "play"), b.W, b.H, Path.Combine(dir, b.Id + ".png"));
            foreach (string[] x in new[] { new[] { "sound_on", "Звук: включён" }, new[] { "sound_off", "Звук: выключен" }, new[] { "full", "На весь экран" }, new[] { "window", "В окне" }, new[] { "back", "Назад" } }) Png(Face(x[1], 560, 110, false), 560, 110, Path.Combine(dir, x[0] + ".png"));
            string t = Path.Combine(dir, "title.png"); if (m.Title.Trim().Length > 0) Png(Head(m.Title.Trim()), 1400, 170, t); else if (File.Exists(t)) File.Delete(t);
            GameSounds.Lay(g); File.WriteAllText(FileOf(g), new JavaScriptSerializer().Serialize(m), new UTF8Encoding(false));
        }
        public static void Remove(Game g) { if (Has(g)) File.Delete(FileOf(g)); } // без menu.json игра начинается сразу
        static Brush Solid(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
        static readonly FontFamily face = new FontFamily("Bahnschrift, Segoe UI");
        public static FrameworkElement Face(string s, double w, double h, bool main)
        {
            Color c = main ? Color.FromRgb(0xFF, 0x3D, 0xA8) : Color.FromRgb(0x22, 0xE6, 0xFF); var t = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(h * .3, h * .1, h * .3, h * .1), Child = new TextBlock { Text = s, FontFamily = face, FontSize = h * .42, Foreground = Brushes.White } };
            return new Border { Width = w, Height = h, Padding = new Thickness(8), Child = new Border { CornerRadius = new CornerRadius((h - 16) / 2), BorderThickness = new Thickness(3), BorderBrush = Solid(255, c.R, c.G, c.B), Background = main ? Solid(0xE8, 0x5C, 0x1E, 0x46) : Solid(0xE8, 0x0D, 0x1B, 0x2C), Child = t, Effect = new DropShadowEffect { Color = c, BlurRadius = 14, ShadowDepth = 0, Opacity = .8 } } };
        }
        public static FrameworkElement Head(string s) { return new Border { Width = 1400, Height = 170, Child = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(20), Child = new TextBlock { Text = s, FontFamily = face, FontSize = 104, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Effect = new DropShadowEffect { Color = Color.FromRgb(0x22, 0xE6, 0xFF), BlurRadius = 26, ShadowDepth = 0 } } } }; }
        static void Png(FrameworkElement e, double w, double h, string file)
        {
            e.Measure(new Size(w, h)); e.Arrange(new Rect(0, 0, w, h)); e.UpdateLayout(); var r = new RenderTargetBitmap((int)w, (int)h, 96, 96, PixelFormats.Pbgra32); r.Render(e); var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(r)); using (var f = File.Create(file)) p.Save(f);
        }
        // Значок игры: его видно в списке, в окне игры и на телефоне.
        public static void Icon(Game g, List<Mark> marks)
        {
            Geometry s = MyIcons.Shape(MyIcons.Tidy(marks), true); if (s.IsEmpty()) throw new InvalidOperationException("Значок пока пустой."); const int n = 192; var v = new DrawingVisual();
            using (DrawingContext d = v.RenderOpen())
            {
                d.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(0x12, 0x20, 0x38), Color.FromRgb(0x3A, 0x16, 0x3C), 45), null, new Rect(0, 0, n, n), 42, 42); d.PushTransform(new TranslateTransform(24, 24)); d.PushTransform(new ScaleTransform(6, 6));
                foreach (var x in new[] { new { C = Solid(0x38, 0x22, 0xE6, 0xFF), T = 3.6 }, new { C = Solid(0xFF, 0xD8, 0xF6, 0xFF), T = 1.6 } }) d.DrawGeometry(null, new Pen(x.C, x.T) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, s);
            }
            var r = new RenderTargetBitmap(n, n, 96, 96, PixelFormats.Pbgra32); r.Render(v); var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(r)); string dir = Path.Combine(g.Own, "assets"); Directory.CreateDirectory(dir); using (var f = File.Create(Path.Combine(dir, "icon.png"))) p.Save(f);
            File.WriteAllText(Path.Combine(g.Own, "icon.json"), new JavaScriptSerializer().Serialize(MyIcons.Tidy(marks)), new UTF8Encoding(false));
        }
        // Значок с телефона. Рисунок из фигур к нему уже не подходит, поэтому его убираем.
        public static void Face(Game g, string base64)
        {
            string dir = Path.Combine(g.Own, "assets"), f = Path.Combine(dir, "icon.png"), old = Path.Combine(g.Own, "icon.json"); if (base64.Length == 0) { foreach (string x in new[] { f, old }) if (File.Exists(x)) File.Delete(x); return; }
            if (base64.Length > 90000) throw new InvalidOperationException("Картинка значка слишком большая."); byte[] b; try { b = Convert.FromBase64String(base64); } catch (FormatException) { throw new InvalidOperationException("Картинка значка не прочиталась."); }
            try { BitmapFrame p = new PngBitmapDecoder(new MemoryStream(b), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0]; if (p.PixelWidth != p.PixelHeight || p.PixelWidth < 32 || p.PixelWidth > 1024) throw new InvalidOperationException("Значок должен быть квадратным, от 32 до 1024 точек."); } catch (InvalidOperationException) { throw; } catch (Exception) { throw new InvalidOperationException("Картинка значка не прочиталась."); }
            Directory.CreateDirectory(dir); File.WriteAllBytes(f, b); if (File.Exists(old)) File.Delete(old);
        }
        // Значок для телефона: тяжёлую картинку уменьшаем.
        public static string Small(Game g)
        {
            string f = Games.Face(g); if (f == null) return ""; byte[] b = File.ReadAllBytes(f); if (b.Length <= 40000) return Convert.ToBase64String(b); var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.DecodePixelWidth = 96; i.StreamSource = new MemoryStream(b); i.EndInit(); i.Freeze();
            var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(i)); var m = new MemoryStream(); p.Save(m); return Convert.ToBase64String(m.ToArray());
        }
        public static List<Mark> Marks(Game g) { string f = Path.Combine(g.Own, "icon.json"); try { if (File.Exists(f)) return new JavaScriptSerializer().Deserialize<List<Mark>>(File.ReadAllText(f, Encoding.UTF8)) ?? new List<Mark>(); } catch (Exception) { } return new List<Mark>(); }
        public static ImageSource Picture(Game g) { string f = Games.Face(g); if (f == null) return null; try { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 96; b.StreamSource = new MemoryStream(File.ReadAllBytes(f)); b.EndInit(); b.Freeze(); return b; } catch (Exception) { return null; } }

        public const string Code = @"import com.badlogic.gdx.Application;
import com.badlogic.gdx.ApplicationListener;
import com.badlogic.gdx.Gdx;
import com.badlogic.gdx.Input;
import com.badlogic.gdx.InputProcessor;
import com.badlogic.gdx.graphics.Texture;
import com.badlogic.gdx.graphics.g2d.SpriteBatch;
import com.badlogic.gdx.math.Vector2;
import com.badlogic.gdx.utils.Array;
import com.badlogic.gdx.utils.JsonReader;
import com.badlogic.gdx.utils.JsonValue;
import com.badlogic.gdx.utils.ScreenUtils;
import com.badlogic.gdx.utils.viewport.FitViewport;
import java.util.function.Supplier;

/** Меню игры. Файл ведёт NeoRing: кнопки берутся из assets/menu.json, картинки из assets/menu. Нет menu.json: игра начинается сразу. */
public class GameMenu implements ApplicationListener {
    /** Свои кнопки меню: игра получает номер нажатой кнопки. */
    public interface Actions { void menu(String id); }
    /** Звук включён в настройках меню. Игра проверяет это перед тем, как что-то сыграть. */
    public static boolean sound = true;

    static final float W = 1600, H = 900;
    static class Key { String id, act; Texture pic; float x, y, w, h; }
    final Supplier<ApplicationListener> make; ApplicationListener game; final Array<Key> main = new Array<>(), more = new Array<>(); Array<Key> page = main;
    SpriteBatch batch; FitViewport view; Texture back, title; float titleX, titleY; boolean open; InputProcessor held; final Vector2 at = new Vector2(); int width, height; final Array<Texture> all = new Array<>();

    public GameMenu(Supplier<ApplicationListener> make) { this.make = make; }

    @Override public void create() {
        if (Options.SOUND) GameSound.load(); width = Gdx.graphics.getWidth(); height = Gdx.graphics.getHeight(); if (!Gdx.files.internal(""menu.json"").exists()) { begin(); return; }
        batch = new SpriteBatch(); view = new FitViewport(W, H); view.update(width, height, true); JsonValue r = new JsonReader().parse(Gdx.files.internal(""menu.json""));
        if (r.getString(""Bg"", """").length() > 0) back = load(r.getString(""Bg"")); if (Gdx.files.internal(""menu/title.png"").exists()) { title = load(""menu/title.png""); titleX = r.getFloat(""TitleX"", W / 2); titleY = r.getFloat(""TitleY"", 150); }
        for (JsonValue b = r.get(""Buttons"").child; b != null; b = b.next) main.add(key(b.getString(""Id""), b.getString(""Do""), b.getFloat(""X""), b.getFloat(""Y""), b.getFloat(""W""), b.getFloat(""H"")));
        String[] own = Gdx.app.getType() == Application.ApplicationType.Desktop ? new String[]{""sound"", ""screen"", ""back""} : new String[]{""sound"", ""back""}; for (int i = 0; i < own.length; i++) more.add(key(own[i], own[i], W / 2 - 280, 290 + i * 150, 560, 110)); marks(); open = true; GameSound.menu();
    }
    Texture load(String f) { Texture t = new Texture(Gdx.files.internal(f), true); t.setFilter(Texture.TextureFilter.MipMapLinearLinear, Texture.TextureFilter.Linear); all.add(t); return t; }
    Key key(String id, String act, float x, float y, float w, float h) { Key k = new Key(); k.id = id; k.act = act; k.x = x; k.y = H - y - h; k.w = w; k.h = h; if (!act.equals(""sound"") && !act.equals(""screen"")) k.pic = load(""menu/"" + id + "".png""); return k; }
    Texture on, off, full, window;
    void marks() {
        for (Key k : more) { if (k.act.equals(""sound"")) { if (on == null) { on = load(""menu/sound_on.png""); off = load(""menu/sound_off.png""); } k.pic = sound ? on : off; } if (k.act.equals(""screen"")) { if (full == null) { full = load(""menu/full.png""); window = load(""menu/window.png""); } k.pic = Gdx.graphics.isFullscreen() ? window : full; } }
    }
    void begin() { if (game != null) { game.pause(); game.dispose(); } Gdx.input.setInputProcessor(null); game = make.get(); game.create(); game.resize(width, height); open = false; GameSound.game(); }
    void show() { game.pause(); held = Gdx.input.getInputProcessor(); Gdx.input.setInputProcessor(null); page = main; open = true; GameSound.menu(); }
    void play() { if (game == null) { begin(); return; } Gdx.input.setInputProcessor(held); open = false; game.resize(width, height); game.resume(); GameSound.game(); }

    @Override public void render() {
        GameSound.tick(); boolean esc = Gdx.input.isKeyJustPressed(Input.Keys.ESCAPE) || Gdx.input.isKeyJustPressed(Input.Keys.BACK);
        if (!open) { if (batch != null && esc) show(); else { game.render(); return; } } else if (esc) { if (page == more) page = main; else if (game != null) { play(); return; } }
        ScreenUtils.clear(.035f, .05f, .1f, 1); view.apply(true); view.unproject(at.set(Gdx.input.getX(), Gdx.input.getY())); batch.setProjectionMatrix(view.getCamera().combined); batch.begin(); batch.setColor(1, 1, 1, 1);
        if (back != null) { float k = Math.max(W / back.getWidth(), H / back.getHeight()), w = back.getWidth() * k, h = back.getHeight() * k; batch.draw(back, (W - w) / 2, (H - h) / 2, w, h); }
        if (title != null && page == main) batch.draw(title, titleX - title.getWidth() / 2f, H - titleY - title.getHeight() / 2f); Key hit = null;
        for (Key k : page) { boolean over = at.x >= k.x && at.x <= k.x + k.w && at.y >= k.y && at.y <= k.y + k.h; if (over) hit = k; float s = over ? 1.05f : 1, w = k.w * s, h = k.h * s; batch.draw(k.pic, k.x + (k.w - w) / 2, k.y + (k.h - h) / 2, w, h); }
        batch.end(); if (hit != null && Gdx.input.justTouched()) press(hit);
    }
    void press(Key k) {
        if (sound) GameSound.play(""click"");
        switch (k.act) {
            case ""play"": play(); break;
            case ""again"": begin(); break;
            case ""more"": page = more; break;
            case ""back"": page = main; break;
            case ""sound"": sound = !sound; marks(); break;
            case ""screen"": if (Gdx.graphics.isFullscreen()) Gdx.graphics.setWindowedMode(1120, 630); else Gdx.graphics.setFullscreenMode(Gdx.graphics.getDisplayMode()); marks(); break;
            case ""exit"": Gdx.app.exit(); break;
            default: play(); if (game instanceof Actions) ((Actions) game).menu(k.id);
        }
    }
    @Override public void resize(int w, int h) { width = w; height = h; if (view != null) { view.update(w, h, true); marks(); } if (game != null && !open) game.resize(w, h); }
    @Override public void pause() { GameSound.hush(); if (game != null && !open) game.pause(); }
    @Override public void resume() { if (open) GameSound.menu(); else GameSound.game(); if (game != null && !open) game.resume(); }
    @Override public void dispose() { GameSound.dispose(); if (game != null) game.dispose(); for (Texture t : all) t.dispose(); if (batch != null) batch.dispose(); }
}
";
    }

    class GameMenuWindow : NeoWindow
    {
        static Brush Dim { get { return new SolidColorBrush(Hue.Rgb(0x8F, 0xB4, 0xC8)); } } static Brush Deep { get { return new SolidColorBrush(Hue.Rgb(0x5C, 0x1E, 0x46)); } }
        readonly Game g; MenuPage page; MenuKey now; string back; bool filling, closed; // back: выбранный файл фона, ещё не скопированный; now: выбранная кнопка
        readonly Canvas field = new Canvas { Width = GameMenus.W, Height = GameMenus.H, Background = new SolidColorBrush(Color.FromRgb(9, 13, 26)), ClipToBounds = true }; readonly TextBox title = Line("Заголовок", 60), text = Line("Надпись на кнопке", 40), wish = Line("Что делает эта кнопка", 1000); readonly ComboBox act = new ComboBox { Height = 34 };
        readonly StackPanel form = new StackPanel(), own = new StackPanel(); readonly Button save = Btn("Сохранить меню", true), add = Btn("+ Кнопка", false), pic = Btn("Фон…", false), bare = Btn("Без фона", false), drop = Btn("Убрать кнопку", false), wipe = Btn("Без меню", false); readonly TextBlock say = Plate(new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left });
        readonly Slider size = new Slider { Minimum = 240, Maximum = 1000, SmallChange = 20, LargeChange = 100, IsMoveToPointEnabled = true, Width = 200, VerticalAlignment = VerticalAlignment.Center };
        static TextBox Line(string s, int max) { var t = new TextBox { Height = 34, MaxLength = max }; AutomationProperties.SetName(t, s); return t; }
        static Button Btn(string s, bool main) { var b = new Button { Content = s, Height = 32, Padding = new Thickness(13, 0, 13, 0), Margin = new Thickness(0, 0, 8, 6) }; if (main) { b.Foreground = Brushes.White; b.Background = Deep; } return b; }
        static TextBlock Word(string s) { return new TextBlock { Text = s, FontSize = 12, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) }; }
        public Game Of { get { return g; } }
        public GameMenuWindow(Game game) : base("Меню игры", true)
        {
            g = game; page = GameMenus.Load(g) ?? GameMenus.Kind(1, g.Name); Width = 720; Height = 760; MinWidth = 500; MinHeight = 480; foreach (string[] a in GameMenus.Acts) act.Items.Add(a[1]); AutomationProperties.SetName(act, "Что делает кнопка"); AutomationProperties.SetName(size, "Ширина кнопки");
            var kinds = new WrapPanel(); for (int i = 0; i < 3; i++) { int k = i; var b = Btn(GameMenus.Kinds[i], false); b.Click += delegate { var m = GameMenus.Kind(k, title.Text); m.Bg = page.Bg; page = m; now = null; Fill(); }; kinds.Children.Add(b); } foreach (Button b in new[] { add, pic, bare }) kinds.Children.Add(b);
            form.Children.Add(Word("Надпись")); form.Children.Add(text); form.Children.Add(Word("Что она делает")); form.Children.Add(act); own.Children.Add(Word("Опишите словами, что должно произойти. Это сделает " + g.With.Name)); own.Children.Add(wish); form.Children.Add(own); var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; row.Children.Add(new TextBlock { Text = "Ширина", FontSize = 13, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 6) }); size.Margin = new Thickness(0, 0, 14, 6); row.Children.Add(size); row.Children.Add(drop); form.Children.Add(row);
            var p = new StackPanel(); p.Children.Add(kinds); p.Children.Add(new Border { CornerRadius = new CornerRadius(12), Child = new Viewbox { Child = field, Stretch = Stretch.Uniform } }); p.Children.Add(Word("Кнопки и заголовок двигаются мышью. Щёлкните по кнопке, чтобы изменить её")); p.Children.Add(Word("Заголовок")); p.Children.Add(title); p.Children.Add(form);
            var foot = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) }; foot.Children.Add(save); foot.Children.Add(wipe); var body = new DockPanel(); foreach (UIElement e in new UIElement[] { say, foot }) { DockPanel.SetDock(e, Dock.Bottom); body.Children.Add(e); } body.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = p, Focusable = false }); Body = body;
            title.TextChanged += delegate { if (!filling) { page.Title = title.Text; Draw(); } }; text.TextChanged += delegate { if (!filling && now != null) { now.Text = text.Text; Draw(); } }; wish.TextChanged += delegate { if (!filling && now != null) now.Wish = wish.Text; }; size.ValueChanged += delegate { if (filling || now == null) return; double mid = now.X + now.W / 2; now.W = Math.Round(size.Value / 20) * 20; now.X = Math.Max(0, Math.Min(GameMenus.W - now.W, mid - now.W / 2)); Draw(); };
            act.SelectionChanged += delegate { if (filling || now == null || act.SelectedIndex < 0) return; now.Do = GameMenus.Acts[act.SelectedIndex][0]; own.Visibility = now.Do == "own" ? Visibility.Visible : Visibility.Collapsed; Draw(); };
            add.Click += delegate { if (page.Buttons.Count >= GameMenus.Most) { Say("Больше " + GameMenus.Most + " кнопок в меню не поместится"); return; } int n = 1; while (page.Buttons.Any(b => b.Id == "b" + n)) n++; double y = page.Buttons.Count == 0 ? 300 : Math.Min(GameMenus.H - 120, page.Buttons.Max(b => b.Y + b.H) + 30); now = new MenuKey { Id = "b" + n, Text = "Кнопка", Do = "own", X = 520, Y = y }; page.Buttons.Add(now); Fill(); text.Focus(); text.SelectAll(); };
            drop.Click += delegate { page.Buttons.Remove(now); now = null; Fill(); }; bare.Click += delegate { page.Bg = ""; back = null; Draw(); };
            pic.Click += delegate { var d = new Microsoft.Win32.OpenFileDialog { Title = "Картинка для фона меню", Filter = "Картинки|*.png;*.jpg;*.jpeg" }; if (d.ShowDialog(this) == true) { back = d.FileName; Draw(); } };
            save.Click += delegate { Save(); }; wipe.Click += delegate { if (!GameMenus.Has(g)) { Say("У игры и так нет меню: она начинается сразу"); return; } if (!Confirm(this, "Убрать меню из игры «" + g.Name + "»? Игра будет начинаться сразу.", "Убрать")) return; try { GameMenus.Remove(g); Say("Меню убрано"); } catch (Exception ex) { Say(ex.Message); } }; Closed += delegate { closed = true; }; Fill();
        }
        void Say(string s) { say.Text = s; }
        void Fill() { filling = true; title.Text = page.Title; form.Visibility = now == null ? Visibility.Collapsed : Visibility.Visible; if (now != null) { text.Text = now.Text; wish.Text = now.Wish ?? ""; size.Value = now.W; act.SelectedIndex = Math.Max(0, Array.FindIndex(GameMenus.Acts, a => a[0] == now.Do)); own.Visibility = now.Do == "own" ? Visibility.Visible : Visibility.Collapsed; } filling = false; Draw(); }
        void Draw()
        {
            field.Children.Clear(); string f = back ?? (page.Bg.Length > 0 ? Path.Combine(g.Dir, "assets", page.Bg) : null); bare.Visibility = f != null ? Visibility.Visible : Visibility.Collapsed;
            if (f != null) try { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = new MemoryStream(File.ReadAllBytes(f)); b.EndInit(); field.Children.Add(new Image { Source = b, Width = GameMenus.W, Height = GameMenus.H, Stretch = Stretch.UniformToFill }); } catch (Exception) { Say("Картинка фона не открылась"); back = null; }
            if (page.Title.Trim().Length > 0) { var t = GameMenus.Head(page.Title.Trim()); Seat(t, page.TitleX - 700, page.TitleY - 85); Move(t, null); }
            foreach (MenuKey k in page.Buttons) { var e = GameMenus.Face(k.Text, k.W, k.H, k.Do == "play"); if (k == now) field.Children.Add(Frame(k)); Seat(e, k.X, k.Y); Move(e, k); }
        }
        static UIElement Frame(MenuKey k) { var r = new System.Windows.Shapes.Rectangle { Width = k.W + 16, Height = k.H + 16, RadiusX = 20, RadiusY = 20, Stroke = Brushes.White, StrokeThickness = 3, StrokeDashArray = new DoubleCollection { 4, 4 }, IsHitTestVisible = false }; Canvas.SetLeft(r, k.X - 8); Canvas.SetTop(r, k.Y - 8); return r; }
        void Seat(FrameworkElement e, double x, double y) { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); field.Children.Add(e); }
        // Тянут за кнопку или заголовок: место округляется до 10, у середины экрана притягивается к ней.
        void Move(FrameworkElement e, MenuKey k)
        {
            e.Cursor = Cursors.SizeAll; ((Border)e).Background = Brushes.Transparent; Point from = new Point(), was = new Point(); bool held = false;
            e.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs a) { a.Handled = true; from = a.GetPosition(field); was = k == null ? new Point(page.TitleX, page.TitleY) : new Point(k.X, k.Y); held = true; e.CaptureMouse(); };
            e.MouseMove += delegate(object s, MouseEventArgs a) { if (!held) return; Vector d = a.GetPosition(field) - from; Point p = Place(k, was + d); Canvas.SetLeft(e, k == null ? p.X - 700 : p.X); Canvas.SetTop(e, k == null ? p.Y - 85 : p.Y); };
            e.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs a) { if (!held) return; held = false; a.Handled = true; e.ReleaseMouseCapture(); if (k != null) now = k; Fill(); };
        }
        Point Place(MenuKey k, Point p)
        {
            double w = k == null ? 0 : k.W, h = k == null ? 0 : k.H, x = Math.Round(p.X / 10) * 10, y = Math.Round(p.Y / 10) * 10; if (Math.Abs(x + w / 2 - GameMenus.W / 2) < 25) x = (GameMenus.W - w) / 2; x = Math.Max(k == null ? 200 : 0, Math.Min(GameMenus.W - (k == null ? 200 : w), x)); y = Math.Max(k == null ? 85 : 0, Math.Min(GameMenus.H - (k == null ? 85 : h), y)); if (k == null) { page.TitleX = x; page.TitleY = y; } else { k.X = x; k.Y = y; } return new Point(x, y);
        }
        // Свои действия ИИ пишет в самой игре. Просьба уходит только о новых и изменённых.
        async void Save()
        {
            var old = GameMenus.Load(g); var fresh = page.Buttons.Where(b => b.Do == "own").ToList(); MenuKey dumb = fresh.FirstOrDefault(b => b.Wish.Trim().Length == 0); if (dumb != null) { now = dumb; Fill(); Say("Опишите, что делает кнопка «" + dumb.Text + "»"); wish.Focus(); return; }
            fresh = fresh.Where(b => old == null || !old.Buttons.Any(o => o.Id == b.Id && o.Do == "own" && o.Wish == b.Wish && o.Text == b.Text)).ToList();
            try { if (back != null) { string dir = Path.Combine(g.Dir, "assets", "menu"); Directory.CreateDirectory(dir); string n = "menu/bg" + (Path.GetExtension(back).ToLowerInvariant() == ".png" ? ".png" : ".jpg"), to = Path.Combine(g.Dir, "assets", n); File.Copy(back, to, true); page.Bg = n; back = null; } GameMenus.Save(g, page); } catch (Exception ex) { Say("Не сохранилось: " + ex.Message); return; }
            if (fresh.Count == 0) { Say("Меню сохранено. Нажмите «Играть» в «Создании игр»"); return; } save.IsEnabled = false; Say("Меню сохранено, передаю " + g.With.Name + " просьбу о своих кнопках…"); string bad = "";
            string ask = "В меню игры есть свои кнопки. Сделай, чтобы они работали: класс MyGame должен реализовать GameMenu.Actions, метод menu(String id) вызывается при нажатии, игра к этому моменту уже создана и показана. Файлы GameMenu.java и menu.json не меняй.\n" + string.Join("\n", fresh.Select(b => "- id \"" + b.Id + "\", надпись «" + b.Text + "»: " + b.Wish.Trim()));
            try { await Task.Run(delegate { Games.Ask(g, ask); }); } catch (Exception ex) { bad = ex.Message; } if (closed) return; save.IsEnabled = true; Say(bad.Length > 0 ? "Меню сохранено, но просьба не ушла: " + bad : g.With.Name + " делает ваши кнопки. Готовые уже работают");
        }
    }
}
