package com.neoring.phone;

import android.Manifest;
import android.app.Activity;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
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
    private TextView link, mic, keys;
    private Button micBtn, keysBtn, appBtn;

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
        text("Нажмите обе кнопки громкости вместе, и поверх любой программы откроется кольцо.", 15, SOFT, 6);

        text("1. Компьютер", 19, CY, 26);
        text("Запустите на компьютере NeoRingLink и введите код из его окна. Телефон и компьютер должны быть в одной сети Wi-Fi.", 14, SOFT, 4);
        String c = Outbox.code(this);
        code = field("Код: XXXX-XXXX-XXXX", c.isEmpty() ? "" : c.substring(0, 4) + "-" + c.substring(4, 8) + "-" + c.substring(8), InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_CAP_CHARACTERS | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        code.setTypeface(Typeface.MONOSPACE);
        address = field("Адрес компьютера (необязательно)", Outbox.prefs(this).getString("address", ""), InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI);
        button("Подключить", MG, v -> connect());
        link = text("", 14, DIM, 8);

        text("2. Микрофон", 19, CY, 26);
        mic = text("", 14, SOFT, 4);
        micBtn = button("Разрешить микрофон", CY, v -> requestPermissions(new String[]{Manifest.permission.RECORD_AUDIO}, 1));

        text("3. Кнопки громкости", 19, CY, 26);
        keys = text("", 14, SOFT, 4);
        keysBtn = button("Открыть специальные возможности", CY, v -> startActivity(new Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS)));
        appBtn = button("Открыть сведения о приложении", CY, v -> startActivity(appInfo()));

        text("Проверка", 19, CY, 26);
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
    private Intent appInfo() { return new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", getPackageName(), null)); }

    @Override protected void onResume() {
        super.onResume();
        boolean m = checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED;
        mic.setText(m ? "Готово: микрофон разрешён." : "Нужен, чтобы записывать голос. Запись идёт, только пока открыто кольцо.");
        micBtn.setVisibility(m ? View.GONE : View.VISIBLE);
        String on = Settings.Secure.getString(getContentResolver(), Settings.Secure.ENABLED_ACCESSIBILITY_SERVICES);
        boolean k = on != null && on.contains(getPackageName() + "/");
        keys.setText(k ? "Готово: кнопки работают." : "Откройте специальные возможности, найдите «NeoRing: две кнопки громкости» и включите. Снимок экрана приложение делает, только когда вы выбираете «Скриншот».\n\n"
                + "Если Android пишет, что настройка ограничена: откройте сведения о приложении, нажмите ⋮ вверху справа и выберите «Разрешить ограниченные настройки», затем включите снова.");
        keysBtn.setVisibility(k ? View.GONE : View.VISIBLE);
        appBtn.setVisibility(k ? View.GONE : View.VISIBLE);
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
        Outbox.prefs(this).edit().putString("code", c).putString("address", address.getText().toString().trim()).remove("last").apply();
        showLink("Ищу компьютер…");
        new Thread(() -> {
            String error = Outbox.flush(getApplicationContext());
            runOnUiThread(() -> showLink(error == null ? "Компьютер подключён." : error + "."));
        }).start();
    }
}
