package com.neoring.phone;

import android.Manifest;
import android.app.Activity;
import android.app.StatusBarManager;
import android.appwidget.AppWidgetManager;
import android.content.ComponentName;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Typeface;
import android.graphics.drawable.Icon;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.provider.Settings;
import android.text.InputType;
import android.view.View;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

/** Первый запуск и связь с компьютером. */
public class SetupActivity extends Screen {
    private static final int CY = 0xFF22E6FF, MG = 0xFFFF3DA8, SOFT = 0xFFD8F6FF, DIM = 0xFF8FB4C8;
    private LinearLayout box, main, devices, list;
    private Button tabMain, tabDevices;
    private TextView now;
    private final java.util.Map<String, String> states = new java.util.HashMap<>();
    private int round;
    private EditText code, address;
    private TextView link, mic, tile, back, shots;
    private Button micBtn, backBtn, shotsBtn;

    private int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }
    private <T extends View> T add(T v, int top) {
        LinearLayout.LayoutParams l = new LinearLayout.LayoutParams(-1, -2);
        l.topMargin = dp(top);
        box.addView(v, l);
        return v;
    }
    private TextView text(String s, float size, int color, int top) {
        TextView t = new TextView(this);
        t.setText(s); t.setTextSize(size); t.setTextColor(color); t.setLineSpacing(0, 1.15f);
        return add(t, top);
    }
    private android.graphics.drawable.Drawable frame(int color) { return Look.soft(this, 0xFF111A2B, color); }
    private Button money;
    private void cash() { try { java.util.List<org.json.JSONObject> l = Money.all(this); money.setText("Сейчас у вас " + Money.say(Money.total(l), Money.sign(l))); } catch (java.io.IOException e) { money.setText("Деньги: " + e.getMessage()); } }
    private Button button(String s, int color, View.OnClickListener l) {
        Button b = new Button(this);
        b.setText(s); b.setAllCaps(false); b.setTextSize(15); b.setTextColor(0xFFFFFFFF); b.setBackground(frame(color)); b.setStateListAnimator(null); b.setMinHeight(dp(48));
        b.setOnClickListener(l);
        return add(b, 10);
    }
    private EditText field(String hint, String value, int type) {
        EditText e = new EditText(this);
        e.setHint(hint); e.setText(value); e.setInputType(type); e.setSingleLine(); e.setTextColor(0xFFFFFFFF); e.setHintTextColor(0xFF6F8FA2); e.setBackground(frame(0xFF2B5C74));
        e.setPadding(dp(12), dp(12), dp(12), dp(12));
        return add(e, 10);
    }

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        LinearLayout page = column();
        page.setPadding(dp(22), 0, dp(22), dp(28));
        box = page;
        LinearLayout tabs = add(new LinearLayout(this), 6);
        tabMain = tab(tabs, "Главное", false);
        tabDevices = tab(tabs, "Девайсы", true);
        main = add(column(), 0);
        devices = add(column(), 0);

        box = devices;
        text("Компьютеры, к которым подключён телефон. Нажмите на компьютер, чтобы работать с ним: пульт, память, области и сервер переключатся сразу.", 14, SOFT, 16);
        list = add(column(), 0);
        link = text("", 14, DIM, 10);

        box = main;
        money = button("", 0xFF2B5C74, v -> startActivity(new Intent(this, MoneyActivity.class)));
        money.setTextSize(17); money.setMinHeight(dp(64));
        sections(main, "Главное", null);
        text("Настройка", 22, 0xFFFFFFFF, 28);
        text("Кольцо открывается поверх любой программы: плиткой в шторке, иконкой «NeoRing Кольцо» или с виджета на домашнем экране.", 15, SOFT, 6);

        text("1. Компьютер", 19, CY, 26);
        now = text("", 14, SOFT, 4);
        button("Открыть «Девайсы»", MG, v -> show(true));
        box = devices;
        text("Добавить компьютер", 19, CY, 26);
        text("Запустите на компьютере NeoRingLink и отсканируйте QR-код из его окна или введите код вручную. При первом подключении телефон и компьютер должны быть в одной сети Wi-Fi. Чтобы связь работала и вне дома, включите на компьютере «Подключаться и через интернет» и дома нажмите на него в списке.", 14, SOFT, 4);
        button("Сканировать QR-код", MG, v -> scan());
        code = field("Код: XXXX-XXXX-XXXX", "", InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_CAP_CHARACTERS | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        code.setTypeface(Typeface.MONOSPACE);
        address = field("Адрес компьютера (необязательно)", "", InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI);
        button("Подключить", CY, v -> connect());
        box = main;

        text("2. Микрофон", 19, CY, 26);
        mic = text("", 14, SOFT, 4);
        micBtn = button("Разрешить микрофон", CY, v -> requestPermissions(new String[]{Manifest.permission.RECORD_AUDIO}, 1));

        text("3. Как открыть кольцо", 19, CY, 26);
        text("• Плитка: опустите шторку двумя пальцами и нажмите «NeoRing». Если плитки нет, " + (Build.VERSION.SDK_INT >= 33 ? "добавьте её кнопкой ниже." : "нажмите карандаш в шторке и перетащите «NeoRing» к остальным.")
                + " Новая плитка может оказаться на второй странице шторки: пролистните влево. Карандаш позволяет перенести её в начало."
                + "\n• Иконка «NeoRing Кольцо»: найдите её среди программ и перетащите на домашний экран."
                + "\n• Виджет: всегда на домашнем экране, микрофон на нём сразу начинает запись."
                + "\n• Экран блокировки: опустите шторку и нажмите плитку «NeoRing». Голос запишется без разблокировки, остальное попросит отпечаток или пароль."
                + "\n\nЧтобы закрыть кольцо или закончить запись, нажмите плитку ещё раз.", 14, SOFT, 4);
        if (Build.VERSION.SDK_INT >= 33) button("Добавить плитку в шторку", CY, v -> addTile());
        button("Добавить виджет на экран", CY, v -> addWidget());
        tile = text("", 14, DIM, 8);

        text("4. Работа в фоне", 19, CY, 26);
        back = text("", 14, SOFT, 4);
        backBtn = button("Разрешить работу в фоне", MG, v -> background());

        if (ShotJob.offered(this)) text("5. Скриншоты", 19, CY, 26);
        shots = text("", 14, SOFT, 4);
        shotsBtn = button("", MG, v -> shots(!ShotJob.wanted(this)));
        if (PayWatch.offered(this)) {
            text("6. Оплаты телефоном", 19, CY, 26);
            pays = text("", 14, SOFT, 4);
            paysBtn = button("", 0xFF2B5C74, v -> { if (!PayWatch.on(this)) payStart(); else if (!PayWatch.allowed(this)) payAccess(); else payOff(); });
            paysApps = button("Выбрать приложения", 0xFF2B5C74, v -> payApps());
        }
        button("Политика конфиденциальности", 0xFF2B5C74, v -> Privacy.show(this));

        ScrollView s = new ScrollView(this);
        s.setFillViewport(true);
        s.addView(page);
        setContentView(framed("NeoRing", s));
        show(b != null ? b.getBoolean("devices") : getIntent().getBooleanExtra("devices", false) || Outbox.code(this).isEmpty() && !getIntent().getBooleanExtra("main", false));
        if (b == null) paired(getIntent());
    }
    @Override protected void onSaveInstanceState(Bundle b) { super.onSaveInstanceState(b); b.putBoolean("devices", devices.getVisibility() == View.VISIBLE); }

    /** С «Девайсов» на «Главное», а с «Главного» из приложения. */
    @Override void back() { if (devices.getVisibility() == View.VISIBLE) show(false); else finishAffinity(); }
    @Override String section() { return devices.getVisibility() == View.VISIBLE ? "Девайсы" : "Главное"; }

    // ---- Вкладка «Девайсы» ----
    private LinearLayout column() { LinearLayout l = new LinearLayout(this); l.setOrientation(LinearLayout.VERTICAL); return l; }
    private Button tab(LinearLayout to, String s, boolean dev) {
        Button b = new Button(this);
        b.setText(s); b.setAllCaps(false); b.setTextSize(16); b.setTextColor(0xFFFFFFFF); b.setStateListAnimator(null); b.setMinHeight(dp(48));
        b.setOnClickListener(v -> show(dev));
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(0, -2, 1);
        if (dev) p.leftMargin = dp(10);
        to.addView(b, p);
        return b;
    }
    private void show(boolean dev) {
        main.setVisibility(dev ? View.GONE : View.VISIBLE); devices.setVisibility(dev ? View.VISIBLE : View.GONE);
        tabMain.setBackground(frame(dev ? 0xFF2B5C74 : MG)); tabDevices.setBackground(frame(dev ? MG : 0xFF2B5C74));
        findViewById(R.id.back).setVisibility(dev ? View.VISIBLE : View.GONE);
        tabMain.setSelected(!dev); tabDevices.setSelected(dev);
        if (dev) check(); else fill();
    }
    /** Рисует список. Состояние каждого компьютера приходит позже из check(). */
    private void fill() {
        java.util.List<Devices.Pc> all = Devices.list(this);
        String active = Outbox.code(this);
        Devices.Pc cur = Devices.find(all, active);
        now.setText(cur == null ? "Пока не подключён ни один компьютер." : "Выбран: " + cur.title() + (all.size() > 1 ? ". Всего компьютеров: " + all.size() + "." : "."));
        list.removeAllViews();
        for (Devices.Pc d : all) {
            boolean on = d.code.equals(active);
            LinearLayout row = new LinearLayout(this);
            row.setBaselineAligned(false);
            Button b = new Button(this);
            String st = states.get(d.code);
            b.setText(d.title() + "\n" + (on ? "Выбран" + (st == null ? "" : ", " + st) : st == null ? "Нажмите, чтобы выбрать" : st));
            b.setAllCaps(false); b.setTextSize(15); b.setTextColor(on ? 0xFFFFFFFF : SOFT); b.setBackground(frame(on ? CY : 0xFF2B5C74)); b.setStateListAnimator(null); b.setMinHeight(dp(64));
            b.setGravity(android.view.Gravity.CENTER_VERTICAL | android.view.Gravity.START); b.setPadding(dp(14), dp(8), dp(14), dp(8));
            b.setOnClickListener(v -> { if (on) search(); else choose(d); });
            row.addView(b, new LinearLayout.LayoutParams(0, -2, 1));
            Button x = new Button(this);
            x.setText("✕"); x.setTextSize(16); x.setTextColor(DIM); x.setBackground(frame(0xFF2B5C74)); x.setStateListAnimator(null); x.setContentDescription("Убрать " + d.title());
            x.setOnClickListener(v -> new android.app.AlertDialog.Builder(this).setMessage("Убрать «" + d.title() + "» с телефона? Чтобы вернуть, снова отсканируйте QR-код.")
                    .setPositiveButton("Убрать", (q, w) -> work(() -> Outbox.forget(getApplicationContext(), d.code), this::check)).setNegativeButton("Отмена", null).show());
            LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(dp(52), -1);
            p.leftMargin = dp(8);
            row.addView(x, p);
            LinearLayout.LayoutParams r = new LinearLayout.LayoutParams(-1, -2);
            r.topMargin = dp(10);
            list.addView(row, r);
        }
    }
    private void work(Runnable slow, Runnable then) { new Thread(() -> { slow.run(); runOnUiThread(then); }).start(); }
    /** Узнаёт, какие компьютеры сейчас отвечают. */
    private void check() {
        int my = ++round;
        fill();
        String active = Outbox.code(this);
        for (Devices.Pc d : Devices.list(this)) if (!d.code.equals(active)) new Thread(() -> {
            String s;
            try { s = Outbox.online(getApplicationContext(), d) ? "в сети" : "не отвечает"; } catch (java.security.GeneralSecurityException e) { s = "не отвечает"; }
            String r = s;
            runOnUiThread(() -> { if (my == round) { states.put(d.code, r); fill(); } });
        }).start();
        if (!active.isEmpty()) search(); else showLink(null);
    }
    private void choose(Devices.Pc d) {
        int n = Outbox.waiting(this).length;
        if (n == 0) { use(d); return; }
        new android.app.AlertDialog.Builder(this).setMessage("Ещё не отправлено: " + n + ". После переключения это уйдёт на «" + d.title() + "».").setPositiveButton("Переключить", (q, w) -> use(d)).setNegativeButton("Отмена", null).show();
    }
    private void use(Devices.Pc d) {
        showLink("Переключаю…");
        work(() -> Outbox.use(getApplicationContext(), d), () -> { code.setText(""); address.setText(""); check(); });
    }

    private void scan() {
        if (checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) startActivityForResult(new Intent(this, ScanActivity.class), 2);
        else requestPermissions(new String[]{Manifest.permission.CAMERA}, 2);
    }
    @Override protected void onActivityResult(int r, int result, Intent i) { if (r == 2 && result == RESULT_OK && i != null) pair(i.getStringExtra("pair")); }
    @Override protected void onNewIntent(Intent i) { super.onNewIntent(i); if (i.getBooleanExtra("devices", false)) show(true); else if (i.getBooleanExtra("main", false)) show(false); paired(i); }
    /** Компьютер прислал код по отладке. Вход .Pair закрыт разрешением DUMP: у обычных программ его нет. */
    private void paired(Intent i) {
        if (i == null || i.getComponent() == null || !i.getComponent().getClassName().endsWith(".Pair") || (i.getFlags() & Intent.FLAG_ACTIVITY_LAUNCHED_FROM_HISTORY) != 0) return;
        pair(i.getStringExtra("pair"));
    }
    private void pair(String s) {
        String[] p = Pairing.parse(s);
        if (p == null) { showLink("Этот код не подходит."); return; }
        show(true);
        choose(Pairing.device(p));
    }
    private void background() {
        if (!Privacy.declared(this, Manifest.permission.REQUEST_IGNORE_BATTERY_OPTIMIZATIONS)) {
            try { startActivity(new Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS)); } catch (android.content.ActivityNotFoundException e) { startActivity(appInfo()); }
            return;
        }
        try { startActivity(new Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, Uri.fromParts("package", getPackageName(), null))); }
        catch (android.content.ActivityNotFoundException e) { startActivity(appInfo()); }
    }
    /** Включает вопрос после скриншота: доступ к фото, затем показ поверх других приложений. */
    private void shots(boolean on) {
        ShotJob.set(this, on);
        showShots();
        if (!on) return;
        if (!ShotJob.canRead(this)) requestPermissions(new String[]{ShotJob.photos()}, 3);
        else if (!Settings.canDrawOverlays(this)) startActivity(new Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.fromParts("package", getPackageName(), null)));
    }
    private void showShots() {
        if (!ShotJob.offered(this)) { shots.setVisibility(View.GONE); shotsBtn.setVisibility(View.GONE); return; }
        boolean w = ShotJob.wanted(this), r = ShotJob.canRead(this), o = Settings.canDrawOverlays(this);
        shots.setText(w && r && o ? "Готово: после каждого скриншота NeoRing спросит, сохранить ли его в общую память."
                : "NeoRing может после каждого скриншота спрашивать, сохранить ли его в общую память. Без вашего «Да» снимок никуда не отправится."
                + (r ? "" : "\n• Нужен доступ к фото: выберите «Разрешить все».") + (o ? "" : "\n• Нужен показ поверх других приложений: включите его для NeoRing."));
        shotsBtn.setText(w && r && o ? "Больше не спрашивать" : w ? "Продолжить настройку" : "Спрашивать после скриншота");
        shotsBtn.setOnClickListener(v -> shots(!(w && r && o)));
    }
    // ---- Оплаты из уведомлений ----
    private TextView pays; private Button paysBtn, paysApps;
    private void showPays() {
        if (pays == null) return;
        boolean on = PayWatch.on(this), ok = on && PayWatch.allowed(this); int n = PayWatch.apps(this).size();
        pays.setText(!on ? "Выключено: расходы вы вносите сами. Если включить, NeoRing будет записывать оплаты из уведомлений банка или кошелька."
                : !ok ? "Почти готово: разрешите NeoRing доступ к уведомлениям. Без него ничего не записывается."
                : "Включено. Приложений выбрано: " + n + ". Записано оплат: " + PayWatch.count(this) + ".");
        paysBtn.setText(!on ? "Включить" : ok ? "Выключить" : "Разрешить доступ");
        paysApps.setText(on && !ok ? "Выключить" : "Выбрать приложения"); paysApps.setVisibility(on ? View.VISIBLE : View.GONE);
        paysApps.setOnClickListener(v -> { if (PayWatch.allowed(this)) payApps(); else { PayWatch.disable(this); showPays(); } });
    }
    private void payStart() {
        new android.app.AlertDialog.Builder(this).setTitle("Оплаты из уведомлений").setMessage("Android даёт такой доступ сразу ко всем уведомлениям, в том числе к переписке и кодам. NeoRing обрабатывает только уведомления приложений, которые вы выберете, а остальные пропускает.\n\n"
                + "Из уведомления берутся сумма, магазин и день. Они попадают в «Деньги» на телефоне и на вашем компьютере. Сам текст не сохраняется.\n\nВыключить можно здесь же в любой момент, записи останутся.").setPositiveButton("Дальше", (d, w) -> payApps()).setNegativeButton("Не включать", null).show();
    }
    private void payApps() {
        java.util.List<String[]> l = PayWatch.choice(this); java.util.Set<String> use = PayWatch.apps(this);
        String[] names = new String[l.size()]; boolean[] on = new boolean[names.length];
        for (int i = 0; i < names.length; i++) { names[i] = l.get(i)[1]; on[i] = use.contains(l.get(i)[0]); }
        android.app.AlertDialog d = new android.app.AlertDialog.Builder(this).setTitle("Чьи уведомления об оплате читать").setMultiChoiceItems(names, on, (q, i, v) -> on[i] = v).setPositiveButton("Готово", null).setNegativeButton("Отмена", null).show();
        d.getButton(android.app.AlertDialog.BUTTON_POSITIVE).setOnClickListener(x -> {
            java.util.Set<String> now = new java.util.HashSet<>();
            for (int i = 0; i < names.length; i++) if (on[i]) now.add(l.get(i)[0]);
            if (now.isEmpty()) { android.widget.Toast.makeText(this, "Выберите хотя бы одно приложение", android.widget.Toast.LENGTH_SHORT).show(); return; }
            d.dismiss(); PayWatch.enable(this, now); showPays();
            if (!PayWatch.allowed(this)) payAccess();
        });
    }
    private void payAccess() {
        new android.app.AlertDialog.Builder(this).setMessage("Сейчас откроются настройки телефона. Включите там доступ для NeoRing.\n\nЕсли переключатель серый или телефон пишет про ограниченные настройки: откройте сведения о приложении NeoRing, нажмите ⋮ вверху, выберите «Разрешить ограниченные настройки» и вернитесь сюда.")
                .setPositiveButton("Открыть", (d, w) -> { try { startActivity(PayWatch.settings(this)); } catch (android.content.ActivityNotFoundException e) { startActivity(new Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS)); } })
                .setNeutralButton("О приложении", (d, w) -> startActivity(appInfo())).setNegativeButton("Позже", null).show();
    }
    private void payOff() { PayWatch.disable(this); showPays(); android.widget.Toast.makeText(this, "Выключено. Прежние записи остались", android.widget.Toast.LENGTH_LONG).show(); }
    private void addWidget() {
        AppWidgetManager m = getSystemService(AppWidgetManager.class);
        if (!m.isRequestPinAppWidgetSupported() || !m.requestPinAppWidget(new ComponentName(this, Widget.class), null, null))
            tile.setText("Удерживайте пустое место на домашнем экране, выберите «Виджеты» и перетащите NeoRing.");
    }
    private void addTile() {
        if (Build.VERSION.SDK_INT < 33) return;
        getSystemService(StatusBarManager.class).requestAddTileService(new ComponentName(this, RingTile.class), "NeoRing", Icon.createWithResource(this, R.drawable.ic_tile), getMainExecutor(), r ->
                tile.setText(r == StatusBarManager.TILE_ADD_REQUEST_RESULT_TILE_ADDED ? "Готово: плитка добавлена."
                        : r == StatusBarManager.TILE_ADD_REQUEST_RESULT_TILE_ALREADY_ADDED ? "Плитка уже есть в шторке."
                        : r == StatusBarManager.TILE_ADD_REQUEST_RESULT_TILE_NOT_ADDED ? "Плитка не добавлена."
                        : "Телефон не смог добавить плитку. Нажмите карандаш в шторке и перетащите «NeoRing» к остальным."));
    }
    private Intent appInfo() { return new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", getPackageName(), null)); }

    @Override protected void onResume() {
        super.onResume();
        cash();
        // Записи с компьютера подтягиваем тихо: если связи нет, видна сумма с телефона.
        if (!Outbox.code(this).isEmpty()) new Thread(() -> { try { Outbox.Link k = Outbox.link(this); Money.sync(this, k.proto, k.pc); runOnUiThread(() -> { if (!isDestroyed()) cash(); }); } catch (Exception ignored) { } }).start();
        boolean m = checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED;
        mic.setText(m ? "Готово: микрофон разрешён." : "Нужен, чтобы записывать голос. Запись начинаете только вы, и всё это время вверху экрана горит зелёный значок микрофона.");
        micBtn.setVisibility(m ? View.GONE : View.VISIBLE);
        boolean f = getSystemService(android.os.PowerManager.class).isIgnoringBatteryOptimizations(getPackageName());
        back.setText(f ? "Готово: телефон не усыпляет NeoRing." : "Без этого телефон усыпляет NeoRing, и записи могут долго ждать отправки. " + (Privacy.declared(this, Manifest.permission.REQUEST_IGNORE_BATTERY_OPTIMIZATIONS) ? "Нажмите кнопку и согласитесь." : "Нажмите кнопку, найдите в списке NeoRing и снимите ограничение."));
        backBtn.setVisibility(f ? View.GONE : View.VISIBLE);
        showShots();
        ShotJob.watch(this); showPays();
        fill(); showLink(null);
    }
    @Override public void onRequestPermissionsResult(int r, String[] p, int[] g) {
        if (r == 2 && g.length > 0) {
            if (g[0] == PackageManager.PERMISSION_GRANTED) { scan(); return; }
            showLink("Без камеры код можно ввести вручную.");
            if (!shouldShowRequestPermissionRationale(Manifest.permission.CAMERA)) startActivity(appInfo());
            return;
        }
        if (r == 3 && g.length > 0) {
            if (g[0] == PackageManager.PERMISSION_GRANTED) shots(true);
            else if (!shouldShowRequestPermissionRationale(ShotJob.photos())) startActivity(appInfo());
            return;
        }
        // После двух отказов Android больше не показывает вопрос, остаются только настройки.
        if (g.length > 0 && g[0] != PackageManager.PERMISSION_GRANTED && !shouldShowRequestPermissionRationale(Manifest.permission.RECORD_AUDIO)) startActivity(appInfo());
    }
    private void showLink(String s) {
        int n = Outbox.waiting(this).length;
        if (s == null) s = Outbox.code(this).isEmpty() ? "Компьютер ещё не подключён." : "Код сохранён.";
        link.setText(n == 0 ? s : s + "\nЖдут отправки: " + n + ".");
    }
    private void connect() {
        String c = Proto.cleanCode(code.getText().toString());
        if (c == null) { showLink("Проверьте код: в нём 12 знаков, без букв I и O и без цифр 0 и 1."); return; }
        Devices.Pc d = new Devices.Pc();
        d.code = c; d.address = address.getText().toString().trim();
        choose(d);
    }
    private void search() {
        showLink("Ищу компьютер…");
        String asked = Outbox.code(this);
        new Thread(() -> {
            String error = Outbox.flush(getApplicationContext());
            runOnUiThread(() -> {
                if (!asked.equals(Outbox.code(this))) return; // уже выбран другой
                states.put(asked, error == null ? "подключён" : "нет связи");
                fill();
                showLink(error == null ? Outbox.far ? "Компьютер подключён через интернет." : Outbox.prefs(this).getString("wan", "").isEmpty() ? "Компьютер подключён." : "Компьютер подключён. Вне дома связь пойдёт через интернет." : error + ".");
            });
        }).start();
    }
}
