package com.neoring.phone;

import android.Manifest;
import android.app.Activity;
import android.app.StatusBarManager;
import android.appwidget.AppWidgetManager;
import android.content.ComponentName;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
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
public class SetupActivity extends Activity {
    private static final int CY = 0xFF22E6FF, MG = 0xFFFF3DA8, SOFT = 0xFFD8F6FF, DIM = 0xFF8FB4C8;
    private LinearLayout box;
    private EditText code, address;
    private TextView link, mic, tile;
    private Button micBtn;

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
    private GradientDrawable frame(int color) { GradientDrawable g = new GradientDrawable(); g.setColor(0xFF111A2B); g.setStroke(dp(1), color); return g; }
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
        box = new LinearLayout(this);
        box.setOrientation(LinearLayout.VERTICAL);
        box.setPadding(dp(22), dp(20), dp(22), dp(28));
        text("NeoRing", 28, 0xFFFFFFFF, 0).setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
        text("Кольцо открывается поверх любой программы: плиткой в шторке, иконкой «NeoRing Кольцо» или с виджета на домашнем экране.", 15, SOFT, 6);

        text("1. Компьютер", 19, CY, 26);
        text("Запустите на компьютере NeoRingLink и введите код из его окна. При первом подключении телефон и компьютер должны быть в одной сети Wi-Fi. Чтобы связь работала и вне дома, включите на компьютере «Подключаться и через интернет» и нажмите здесь «Подключить» ещё раз.", 14, SOFT, 4);
        String c = Outbox.code(this);
        code = field("Код: XXXX-XXXX-XXXX", c.isEmpty() ? "" : c.substring(0, 4) + "-" + c.substring(4, 8) + "-" + c.substring(8), InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_CAP_CHARACTERS | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        code.setTypeface(Typeface.MONOSPACE);
        address = field("Адрес компьютера (необязательно)", Outbox.prefs(this).getString("address", ""), InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI);
        button("Подключить", MG, v -> connect());
        link = text("", 14, DIM, 8);

        text("2. Микрофон", 19, CY, 26);
        mic = text("", 14, SOFT, 4);
        micBtn = button("Разрешить микрофон", CY, v -> requestPermissions(new String[]{Manifest.permission.RECORD_AUDIO}, 1));

        text("3. Как открыть кольцо", 19, CY, 26);
        text("• Плитка: опустите шторку двумя пальцами и нажмите «NeoRing». Если плитки нет, " + (Build.VERSION.SDK_INT >= 33 ? "добавьте её кнопкой ниже." : "нажмите карандаш в шторке и перетащите «NeoRing» к остальным.")
                + " Новая плитка может оказаться на второй странице шторки: пролистните влево. Карандаш позволяет перенести её в начало."
                + "\n• Иконка «NeoRing Кольцо»: найдите её среди программ и перетащите на домашний экран."
                + "\n• Виджет: всегда на домашнем экране, микрофон на нём сразу начинает запись."
                + "\n\nЧтобы закрыть кольцо или закончить запись, нажмите плитку ещё раз.", 14, SOFT, 4);
        if (Build.VERSION.SDK_INT >= 33) button("Добавить плитку в шторку", CY, v -> addTile());
        button("Добавить виджет на экран", CY, v -> addWidget());
        tile = text("", 14, DIM, 8);

        text("Разделы", 19, CY, 26);
        button("Показать кольцо", MG, v -> startActivity(new Intent(this, RingActivity.class)));

        button("Открыть общую память", MG, v -> startActivity(new Intent(this, MemoryActivity.class)));
        button("Открыть сервер", MG, v -> startActivity(new Intent(this, ServerActivity.class)));
        button("Открыть пульт: мышь и джойстик", MG, v -> startActivity(new Intent(this, RemoteActivity.class)));

        ScrollView s = new ScrollView(this);
        s.setFillViewport(true);
        s.setFitsSystemWindows(true);
        s.addView(box);
        setContentView(s);
    }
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
        boolean m = checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED;
        mic.setText(m ? "Готово: микрофон разрешён." : "Нужен, чтобы записывать голос. Запись идёт, только пока открыто кольцо.");
        micBtn.setVisibility(m ? View.GONE : View.VISIBLE);
        showLink(null);
    }
    @Override public void onRequestPermissionsResult(int r, String[] p, int[] g) {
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
        if (!c.equals(Outbox.code(this))) Outbox.prefs(this).edit().remove("wan").apply(); // другой компьютер
        Outbox.prefs(this).edit().putString("code", c).putString("address", address.getText().toString().trim()).remove("last").apply();
        showLink("Ищу компьютер…");
        new Thread(() -> {
            String error = Outbox.flush(getApplicationContext());
            runOnUiThread(() -> showLink(error == null ? Outbox.far ? "Компьютер подключён через интернет." : Outbox.prefs(this).getString("wan", "").isEmpty() ? "Компьютер подключён." : "Компьютер подключён. Вне дома связь пойдёт через интернет." : error + "."));
        }).start();
    }
}
