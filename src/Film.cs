// «Только видео»: окно браузера сжимается до одного ролика. Без строки адреса, без полей и лишних надписей.
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace NeoRing
{
    partial class BrowserWindow
    {
        // Страница остаётся прежней: ролик растягивается на всё окошко, остальное прячется. Так звук, субтитры и место в ролике не сбиваются.
        // Сообщения странице и от неё: seen, none — есть ли ролик; on W H — его размер; lost — ролик пропал; drag — окошко тянут; big, less — крупнее, мельче.
        const string Script = @"(function(){
if(window.top!==window||window.__neoFilm)return;var say=function(s){try{chrome.webview.postMessage('film:'+s)}catch(e){}};
var root=null,vid=null,sheet=null,seen=null,size='',miss=0,down=null,pulled=false;
function area(e){var r=e.getBoundingClientRect();return r.width*r.height}
function find(){var b=null,n=0;document.querySelectorAll('video').forEach(function(v){var a=area(v);if(a<20000||getComputedStyle(v).visibility=='hidden'&&!root)return;if(!v.paused)a*=4;if(a>n){n=a;b=v}});
if(!b)document.querySelectorAll('iframe').forEach(function(f){var r=f.getBoundingClientRect();if(r.width<300||r.height<170||!(f.allowFullscreen||/fullscreen/.test(f.allow||'')))return;var a=area(f);if(a>n){n=a;b=f}});return b}
function mark(v){vid=v;root=v.closest('.html5-video-player')||v;for(var p=root.parentElement;p;p=p.parentElement)p.setAttribute('data-neo-up','');root.setAttribute('data-neo-film','');document.documentElement.setAttribute('data-neo-on','');if(v.tagName=='VIDEO'&&root===v&&!v.controls){v.controls=true;v.setAttribute('data-neo-ctl','')}setTimeout(function(){dispatchEvent(new Event('resize'))},60);size='';tell()}
function wipe(){['data-neo-up','data-neo-film','data-neo-on'].forEach(function(a){document.querySelectorAll('['+a+']').forEach(function(e){e.removeAttribute(a)})});document.querySelectorAll('[data-neo-ctl]').forEach(function(e){e.controls=false;e.removeAttribute('data-neo-ctl')});root=vid=null}
function tell(){if(!vid)return;var w=vid.videoWidth||0,h=vid.videoHeight||0;if(vid.tagName!='VIDEO'){w=16;h=9}var s=w+' '+h;if(w&&h&&s!=size){size=s;say('on '+s)}}
var css='html[data-neo-on]{overflow:hidden!important;background:#000!important}html[data-neo-on] body{overflow:hidden!important;background:#000!important}'
+'html[data-neo-on] body *:not([data-neo-film]):not([data-neo-film] *){visibility:hidden!important}'
+'[data-neo-up]{transform:none!important;translate:none!important;scale:none!important;rotate:none!important;filter:none!important;backdrop-filter:none!important;perspective:none!important;contain:none!important;container-type:normal!important;will-change:auto!important;clip-path:none!important;mask:none!important;opacity:1!important;content-visibility:visible!important;animation:none!important}'
+'[data-neo-film]{visibility:visible!important;position:fixed!important;inset:0!important;width:100vw!important;height:100vh!important;min-width:0!important;min-height:0!important;max-width:none!important;max-height:none!important;margin:0!important;padding:0!important;border:0!important;border-radius:0!important;transform:none!important;z-index:2147483647!important;background:#000!important;object-fit:contain!important}'
+'[data-neo-film] .html5-video-container{width:100%!important;height:100%!important}[data-neo-film] video{left:0!important;top:0!important;width:100%!important;height:100%!important;object-fit:contain!important;transform:none!important;border-radius:0!important}'
+['.ytp-chrome-top','.ytp-gradient-top','.ytp-ce-element','.ytp-pause-overlay','.ytp-pause-overlay-container','.ytp-cards-teaser','.ytp-cards-button','.iv-branding','.ytp-suggested-action','.ytp-size-button','.ytp-miniplayer-button','.ytp-remote-button','.ytp-fullerscreen-edu-button'].map(function(s){return '[data-neo-film] '+s}).join(',')+'{display:none!important}';
window.__neoFilm={on:function(){if(!sheet){sheet=new CSSStyleSheet();sheet.replaceSync(css);document.adoptedStyleSheets=document.adoptedStyleSheets.concat([sheet])}if(root&&root.isConnected){size='';tell();return}wipe();var v=find();if(v){miss=0;mark(v);on=true}else say('none')},
off:function(){on=false;wipe();if(sheet){document.adoptedStyleSheets=document.adoptedStyleSheets.filter(function(s){return s!==sheet});sheet=null}setTimeout(function(){dispatchEvent(new Event('resize'))},60)}};var on=false;
function look(){if(!document.body)return;if(on){if(!root||!root.isConnected||!vid.isConnected||area(root)<100){var v=find();if(v){wipe();miss=0;mark(v)}else if(++miss>4){say('lost')}}else{miss=0;tell()}return}var f=find()?'seen':'none';if(f!=seen){seen=f;say(f)}}
setInterval(look,900);['loadedmetadata','playing'].forEach(function(n){document.addEventListener(n,function(){look()},true)});
function free(e){if(!on||e.button||!e.isPrimary&&e.type.indexOf('pointer')==0)return false;var t=e.target;if(!t||!t.closest)return false;if(t.closest('button,a,input,select,textarea,[role=slider],[role=menu],[role=dialog],.ytp-chrome-bottom,.ytp-popup,.ytp-settings-menu,.ytp-ad-module *'))return false;return !(t.hasAttribute&&t.hasAttribute('data-neo-film')&&t.controls&&e.clientY>innerHeight-76)}
addEventListener('pointerdown',function(e){pulled=false;down=null;if(free(e)){down=[e.screenX,e.screenY];e.stopImmediatePropagation()}},true);
addEventListener('mousedown',function(e){if(free(e))e.stopImmediatePropagation()},true);
addEventListener('pointermove',function(e){if(!down)return;if(!(e.buttons&1)){down=null;return}if(Math.abs(e.screenX-down[0])>5||Math.abs(e.screenY-down[1])>5){down=null;pulled=true;say('drag')}},true);
['pointerup','pointercancel'].forEach(function(n){addEventListener(n,function(){down=null},true)});
addEventListener('click',function(e){if(pulled){pulled=false;if(on){e.preventDefault();e.stopImmediatePropagation()}}},true);
addEventListener('dragstart',function(e){if(on)e.preventDefault()},true);
addEventListener('wheel',function(e){if(!on)return;e.preventDefault();e.stopImmediatePropagation();if(e.ctrlKey)say(e.deltaY<0?'big':'less')},{capture:true,passive:false});
})()";
        const double FilmLeast = 220, FilmRim = 2 * NeoFrame.Pad + 2; // самая маленькая ширина ролика; сколько окно шире ролика
        static double filmWide = 420; // ширина, которую выбрали в прошлый раз
        bool film, wanted, wasPinned; double ratio = 16 / 9.0; Size pageSize; Popup bar; Button barSound, barPin; DispatcherTimer near1; Native.POINT lastAt; DateTime moved; DateTime until = DateTime.MaxValue;

        // Ролик на YouTube: для такой ссылки в подсказках есть строка «Только видео».
        static bool Clip(string url)
        {
            Uri u; if (url == null || !Uri.TryCreate(url, UriKind.Absolute, out u)) return false; string h = u.Host.ToLowerInvariant(); if (h.StartsWith("www.") || h.StartsWith("m.")) h = h.Substring(h.IndexOf('.') + 1);
            return h == "youtu.be" && u.AbsolutePath.Length > 5 || h == "youtube.com" && (u.AbsolutePath == "/watch" && u.Query.Contains("v=") || u.AbsolutePath.StartsWith("/shorts/") || u.AbsolutePath.StartsWith("/live/"));
        }
        void FilmSetup(CoreWebView2 c)
        {
            var wait = c.AddScriptToExecuteOnDocumentCreatedAsync(Script);
            c.WebMessageReceived += delegate(object s, CoreWebView2WebMessageReceivedEventArgs e)
            {
                string m; try { m = e.TryGetWebMessageAsString(); } catch (ArgumentException) { return; } if (m == null || !m.StartsWith("film:") || m.Length > 60) return; string[] p = m.Substring(5).Split(' ');
                Dispatcher.BeginInvoke(new Action(delegate { if (!closed && view != null) Told(p); }));
            };
            c.NavigationStarting += delegate { if (!film && !wanted) clip.Visibility = Visibility.Collapsed; else until = DateTime.MaxValue; };
            c.NavigationCompleted += delegate { if (film || wanted) { FilmAsk(); until = DateTime.Now.AddSeconds(12); Watch(); } };
        }
        void Told(string[] p)
        {
            if (p[0] == "seen") { clip.Visibility = Visibility.Visible; if (film || wanted) FilmAsk(); }
            else if (p[0] == "none") { if (!film && !wanted) clip.Visibility = Visibility.Collapsed; }
            else if (p[0] == "on" && p.Length == 3 && (film || wanted))
            {
                int w, h; if (!int.TryParse(p[1], out w) || !int.TryParse(p[2], out h) || w < 1 || h < 1) return; until = DateTime.MaxValue; double r = Math.Max(.3, Math.Min(4, (double)w / h)); bool same = Math.Abs(r - ratio) < .01; ratio = r;
                if (!film) Shrink(); else if (!same) FilmSize(Usual);
            }
            else if (p[0] == "lost" && film) Film(false);
            else if (p[0] == "drag" && film) Haul();
            else if (p[0] == "big" && film) FilmSize(Width * 1.1); else if (p[0] == "less" && film) FilmSize(Width / 1.1);
        }
        void FilmAsk() { if (view != null) try { var t = view.CoreWebView2.ExecuteScriptAsync("window.__neoFilm&&__neoFilm.on()"); } catch (InvalidOperationException) { } catch (COMException) { } }
        // Включить или вернуть обычную страницу. Окошко сожмётся, когда страница ответит, что ролик есть.
        public void Film(bool on)
        {
            if (on) { if (film || closed) return; wanted = true; until = DateTime.Now.AddSeconds(20); Watch(); FilmAsk(); return; }
            wanted = false; until = DateTime.MaxValue; if (view != null) try { var t = view.CoreWebView2.ExecuteScriptAsync("window.__neoFilm&&__neoFilm.off()"); } catch (InvalidOperationException) { } catch (COMException) { }
            if (!film) { if (near1 != null) near1.Stop(); return; }
            film = false; near1.Stop(); bar.IsOpen = false; strip.Visibility = Visibility.Visible; place.Margin = new Thickness(0, 6, 0, 0); MinWidth = Thin; MinHeight = 240; Width = Math.Max(Thin, pageSize.Width); Height = Math.Max(240, pageSize.Height); Title = name;
            UpdateLayout(); Onto(); if (!wasPinned) Pin(false); else Pins(); if (live) Reveal();
        }
        void Shrink()
        {
            Unfull(); if (WindowState != WindowState.Normal) WindowState = WindowState.Normal; wanted = false; film = true; pageSize = new Size(Width, Height); wasPinned = Pinned; Seek1(false); Hush1();
            strip.Visibility = Visibility.Collapsed; place.Margin = new Thickness(0); MinWidth = 120; MinHeight = 90; FilmSize(Usual); if (!Pinned) Pin(true); else Pins(); if (live) Reveal(); Watch();
        }
        // Окошко возвращается после перезапуска: оно маленькое сразу, ещё до того как ролик загрузился.
        void FilmBack(double w, double h)
        {
            film = true; wasPinned = true; pageSize = new Size(620, 440); if (w > FilmRim + 60 && h > FilmRim + 40) ratio = Math.Max(.3, Math.Min(4, (w - FilmRim) / (h - FilmRim))); if (ratio > 1) filmWide = w - FilmRim;
            strip.Visibility = Visibility.Collapsed; place.Margin = new Thickness(0); MinWidth = 120; MinHeight = 90; Width = w; Height = h;
        }
        // Высокий ролик занимает на экране столько же места, сколько обычный.
        double Usual { get { return FilmRim + (ratio > 1 ? filmWide : filmWide * Math.Sqrt(ratio * 9 / 16)); } }
        double FilmHigh(double w) { return Math.Round((w - FilmRim) / ratio + FilmRim); }
        // Ширина окна с роликом. Высота всегда по ролику, поэтому чёрных полос нет.
        void FilmSize(double w)
        {
            Native.RECT a = Work(); double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX, maxW = (a.R - a.L) / dpi, maxH = (a.B - a.T) / dpi * .9; double least = ratio < 1 ? FilmLeast * .7 : FilmLeast;
            w = Math.Max(least + FilmRim, Math.Min(maxW, w)); if (FilmHigh(w) > maxH) w = Math.Floor((maxH - FilmRim) * ratio + FilmRim); Width = w; Height = FilmHigh(w); UpdateLayout(); Onto(); if (!Lent && ratio > 1) filmWide = w - FilmRim;
        }
        Native.RECT Work()
        {
            Native.RECT r = Place; var mi = new Native.MONITORINFO(); mi.size = Marshal.SizeOf(mi); Native.GetMonitorInfo(Native.MonitorFromPoint(new Native.POINT { X = (r.L + r.R) / 2, Y = (r.T + r.B) / 2 }, 2), ref mi); return mi.work;
        }
        // Окно выросло у края экрана: сдвинуть его так, чтобы оно было видно целиком.
        void Onto()
        {
            Native.RECT r = Place, a = Work(); int rim = (int)(NeoFrame.Pad * VisualTreeHelper.GetDpi(this).DpiScaleX), x = Math.Max(a.L - rim, Math.Min(a.R + rim - (r.R - r.L), r.L)), y = Math.Max(a.T - rim, Math.Min(a.B + rim - (r.B - r.T), r.T)); if (x != r.L || y != r.T) Native.SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, x, y, 0, 0, 0x15);
        }
        // За края окошко меняет размер вместе с роликом.
        IntPtr Sizing(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg != 0x214 || !film) return IntPtr.Zero; var r = (Native.RECT)Marshal.PtrToStructure(l, typeof(Native.RECT)); int side = w.ToInt32(); double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX, least = (ratio < 1 ? FilmLeast * .7 : FilmLeast) + FilmRim, wide; Native.RECT a = Work();
            wide = side == 3 || side == 6 ? ((r.B - r.T) / dpi - FilmRim) * ratio + FilmRim : (r.R - r.L) / dpi; wide = Math.Max(least, wide); double most = (a.B - a.T) / dpi; if (FilmHigh(wide) > most) wide = (most - FilmRim) * ratio + FilmRim;
            int pw = (int)Math.Round(wide * dpi), ph = (int)Math.Round(FilmHigh(wide) * dpi); if (side == 1 || side == 4 || side == 7) r.L = r.R - pw; else r.R = r.L + pw; if (side == 3 || side == 4 || side == 5) r.T = r.B - ph; else r.B = r.T + ph;
            Marshal.StructureToPtr(r, l, false); filmWide = wide - FilmRim; handled = true; return new IntPtr(1);
        }
        // Окошко едет за мышью, пока держат левую кнопку.
        DispatcherTimer hauling;
        void Haul()
        {
            if (hauling != null) return; afoot = this; Native.POINT p0; Native.GetCursorPos(out p0); Native.RECT r0 = Place; IntPtr h = new WindowInteropHelper(this).Handle; hauling = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(10) };
            hauling.Tick += delegate
            {
                if (closed || !film || Native.GetAsyncKeyState(1) >= 0 && Native.GetAsyncKeyState(2) >= 0) { hauling.Stop(); hauling = null; afoot = null; if (!closed && film) { Hold(); Onto(); Beside1(); } return; }
                Native.POINT p; Native.GetCursorPos(out p); Native.SetWindowPos(h, IntPtr.Zero, r0.L + p.X - p0.X, r0.T + p.Y - p0.Y, 0, 0, 0x15);
            };
            hauling.Start();
        }
        // ---- кнопки поверх ролика: видны, только пока над ним двигают мышь ----
        void Bar()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal }; var hold = new Border { Background = Brushes.Transparent, Cursor = Cursors.SizeAll, ToolTip = "Потяните, чтобы сдвинуть окошко", Child = new TextBlock { Text = "\uE784", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, Width = 26, TextAlignment = TextAlignment.Center, Foreground = Cyan, VerticalAlignment = VerticalAlignment.Center } }; hold.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; Haul(); };
            barSound = Icon("\uE767", "Выключить звук"); barSound.Click += delegate { Mute(!muted); }; barPin = Icon("\uE718", "Поверх других программ"); barPin.Click += delegate { wasPinned = !Pinned; Pin(!Pinned); }; Button page1 = Icon("\uE8A0", "Вернуть всю страницу"), off = Icon("\uE8BB", "Закрыть"); page1.Click += delegate { Film(false); }; off.Click += delegate { Shut(); };
            row.Children.Add(hold); foreach (Button b in new[] { barSound, barPin, page1, off }) { b.Width = b.Height = 28; b.FontSize = 12; b.Margin = new Thickness(1, 0, 1, 0); row.Children.Add(b); }
            var box = new Border { Child = row, Background = new SolidColorBrush(Hue.Argb(0xDD, 0x0A, 0x11, 0x1E)), CornerRadius = new CornerRadius(16), Padding = new Thickness(3, 2, 4, 2) }; box.Resources.MergedDictionaries.Add(Settings.Skin()); System.Windows.Documents.TextElement.SetForeground(box, Brushes.White);
            bar = new Popup { AllowsTransparency = true, StaysOpen = true, PlacementTarget = place, Placement = PlacementMode.Relative, Child = box }; box.SizeChanged += delegate { BarAt(); }; LocationChanged += delegate { BarAt(); }; SizeChanged += delegate { BarAt(); }; IsVisibleChanged += delegate { if (!IsVisible) bar.IsOpen = false; }; Closed += delegate { bar.IsOpen = false; if (near1 != null) near1.Stop(); };
        }
        void BarAt() { double w = ((FrameworkElement)bar.Child).ActualWidth, x = Math.Max(4, place.ActualWidth - w - 8); bar.VerticalOffset = 8; if (bar.IsOpen) bar.HorizontalOffset = x + 1; bar.HorizontalOffset = x; } // Popup сам за окном не едет: его двигает смена отступа
        void Watch()
        {
            if (bar == null) Bar(); if (near1 == null) { near1 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) }; near1.Tick += delegate { Near1(); }; } near1.Start();
        }
        void Near1()
        {
            if (closed) { near1.Stop(); return; }
            if (DateTime.Now > until) { until = DateTime.MaxValue; bool was = wanted; Film(false); if (was) App.Notify("Только видео", "На этой странице ролика не видно. Включите его и нажмите кнопку ещё раз."); return; }
            if (!film) return; Native.POINT p; Native.GetCursorPos(out p); if (p.X != lastAt.X || p.Y != lastAt.Y) { lastAt = p; moved = DateTime.Now; }
            Native.RECT r = Place; bool on = IsVisible && !full && !Moving && WindowState == WindowState.Normal && p.X >= r.L && p.X < r.R && p.Y >= r.T && p.Y < r.B;
            if (on) { var src = bar.IsOpen ? PresentationSource.FromVisual(bar.Child) as HwndSource : null; bool over = src != null && ((FrameworkElement)bar.Child).IsMouseOver; IntPtr h = Native.WindowFromPoint(p); uint pid; Native.GetWindowThreadProcessId(h, out pid); on = over || (DateTime.Now - moved).TotalSeconds < 2.5 && (pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id || Web.Ours(pid)); }
            if (on != bar.IsOpen) { if (on) BarLook(); bar.IsOpen = on; if (on) BarAt(); }
        }
        void BarLook()
        {
            if (barSound == null) return; var pink = new SolidColorBrush(Hue.Rgb(0xFF, 0x3D, 0xA8)); barSound.Content = muted ? "\uE74F" : "\uE767"; barSound.ToolTip = muted ? "Включить звук" : "Выключить звук"; barPin.Content = Pinned ? "\uE840" : "\uE718"; barPin.ToolTip = Pinned ? "Окошко лежит поверх других программ. Нажмите, чтобы оно закрывалось вместе с NeoRing" : "Поверх других программ";
            foreach (Button b in new[] { barSound, barPin }) { System.Windows.Automation.AutomationProperties.SetName(b, (string)b.ToolTip); if (b == barSound ? muted : Pinned) b.Foreground = pink; else b.ClearValue(ForegroundProperty); }
        }
    }
}
