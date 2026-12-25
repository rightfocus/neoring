package com.neoring.phone;

import android.app.AlertDialog;
import android.os.Bundle;
import android.text.InputFilter;
import android.text.InputType;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import java.io.IOException;
import java.time.LocalDate;
import java.time.YearMonth;
import java.time.format.DateTimeFormatter;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import org.json.JSONObject;

/** Доходы, расходы и текущая сумма. Записывать можно без связи: компьютер получит всё позже. */
public class MoneyActivity extends Screen {
    private static final int CY = Look.CY, MG = Look.MG, SOFT = 0xFFD8F6FF, DIM = 0xFF8FB4C8, LINE = 0xFF2B5C74, BOX = 0xFF111A2B, PLUS = 0xFF3DFFB0, MINUS = 0xFFFF8FB8;
    private static final String[] SIGNS = {"₴", "$", "€", "₽", "zł", "£", "₸", "Br"};
    private static final Locale RU = new Locale("ru");
    private final ExecutorService net = Executors.newSingleThreadExecutor();
    private TextView total, status, month, sums;
    private Button date, sign, bank;
    private EditText sum, note;
    private LinearLayout list;
    private LocalDate day = LocalDate.now();
    private boolean today = true;
    private YearMonth shown = YearMonth.now();
    private List<JSONObject> all = new ArrayList<>();

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        LinearLayout page = column();
        page.setPadding(dp(18), dp(4), dp(18), dp(28));
        page.addView(text("Сейчас у вас", 14, DIM));
        total = text("", 38, 0xFFFFFFFF); page.addView(total);
        status = text("", 13, DIM); put(page, status, 2);
        LinearLayout r = row(page, 10);
        r.addView(button("Указать, сколько есть", LINE, this::real), part(2.4f)); sign = button("₴", LINE, this::currency); r.addView(sign, part(1));

        r = row(page, 6); bank = button("", LINE, this::bank); r.addView(bank, part(1));

        sum = field(page, "Сумма, например 85 или 1 200,50", 24); sum.setTextSize(20); sum.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS); sum.setRawInputType(InputType.TYPE_CLASS_PHONE);
        note = field(page, "На что или откуда", 200);
        r = row(page, 8); date = button("Сегодня", LINE, this::when); r.addView(date, part(1));
        r.addView(button("− Расход", MG, () -> add("out")), part(1)); r.addView(button("+ Доход", CY, () -> add("in")), part(1));

        r = row(page, 22); r.setGravity(Gravity.CENTER_VERTICAL);
        Button back = button("‹", LINE, () -> { shown = shown.minusMonths(1); draw(); }), next = button("›", LINE, () -> { shown = shown.plusMonths(1); draw(); });
        back.setContentDescription("Прошлый месяц"); next.setContentDescription("Следующий месяц");
        month = text("", 17, CY); month.setGravity(Gravity.CENTER);
        r.addView(back, new LinearLayout.LayoutParams(dp(56), -2)); r.addView(month, new LinearLayout.LayoutParams(0, -2, 1)); r.addView(next, new LinearLayout.LayoutParams(dp(56), -2));
        sums = text("", 14, SOFT); sums.setGravity(Gravity.CENTER); put(page, sums, 6);
        list = column(); page.addView(list);
        ScrollView s = new ScrollView(this); s.addView(page);
        setContentView(framed("Деньги", s));
    }
    @Override protected void onStart() { super.onStart(); if (today) day = LocalDate.now(); read(); sync(); fromBank(false); PayWatch.changed = () -> runOnUiThread(() -> { if (!isDestroyed()) { read(); sync(); } }); }
    @Override protected void onStop() { super.onStop(); PayWatch.changed = null; }
    @Override protected void onDestroy() { super.onDestroy(); net.shutdownNow(); }

    private int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }
    private LinearLayout column() { LinearLayout l = new LinearLayout(this); l.setOrientation(LinearLayout.VERTICAL); return l; }
    private void put(LinearLayout to, View v, int top) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(-1, -2); p.topMargin = dp(top); to.addView(v, p); }
    private LinearLayout row(LinearLayout to, int top) { LinearLayout r = new LinearLayout(this); put(to, r, top); return r; }
    private LinearLayout.LayoutParams part(float w) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(0, -2, w); p.leftMargin = p.rightMargin = dp(3); return p; }
    private TextView text(String s, float size, int color) { TextView t = new TextView(this); t.setText(s); t.setTextSize(size); t.setTextColor(color); return t; }
    private Button button(String s, int line, Runnable r) {
        Button b = new Button(this);
        b.setText(s); b.setAllCaps(false); b.setTextSize(15); b.setTextColor(0xFFFFFFFF); b.setBackground(Look.soft(this, BOX, line)); b.setStateListAnimator(null); b.setMinHeight(dp(50)); b.setMinWidth(0); b.setMinimumWidth(0); b.setPadding(dp(8), 0, dp(8), 0);
        b.setOnClickListener(v -> r.run());
        return b;
    }
    private EditText field(LinearLayout to, String hint, int max) {
        EditText e = new EditText(this);
        e.setHint(hint); e.setHintTextColor(DIM); e.setTextColor(0xFFFFFFFF); e.setTextSize(16); e.setSingleLine(); e.setBackground(Look.soft(this, BOX, LINE)); e.setPadding(dp(16), dp(13), dp(16), dp(13)); e.setFilters(new InputFilter[]{new InputFilter.LengthFilter(max)});
        put(to, e, 10);
        return e;
    }
    private static String named(LocalDate d) { LocalDate n = LocalDate.now(); return d.equals(n) ? "Сегодня" : d.equals(n.minusDays(1)) ? "Вчера" : d.format(DateTimeFormatter.ofPattern(d.getYear() == n.getYear() ? "d MMMM" : "d MMMM yyyy", RU)); }

    private void read() { try { all = Money.all(this); draw(); } catch (IOException e) { status.setText(e.getMessage() + "."); } }
    private void sync() {
        if (Outbox.code(this).isEmpty()) { status.setText("Записи хранятся на телефоне. Подключите компьютер, и они появятся там."); return; }
        status.setText("Сверяю с компьютером…");
        net.execute(() -> {
            String said;
            try { Outbox.Link l = Outbox.link(this); Money.sync(this, l.proto, l.pc); said = "Записи на телефоне и компьютере совпадают"; }
            catch (Exception e) { said = Outbox.why(e) + (Money.waiting(this) ? ". Записи сохранены здесь, отправлю позже." : ". Показаны записи с телефона."); }
            String s = said;
            runOnUiThread(() -> { if (isDestroyed()) return; read(); status.setText(s); });
        });
    }
    // ---- monobank ----
    private boolean checking;
    private void named() { bank.setText(!Bank.on(this) ? "Траты из monobank: подключить" : checking ? "monobank: проверяю…" : Bank.denied(this) ? "monobank: нужен новый токен" : "monobank: " + Bank.status(this).substring(0, 1).toLowerCase(RU) + Bank.status(this).substring(1)); }
    private void fromBank(boolean ask) {
        named();
        if (!Bank.on(this) || checking || Bank.denied(this)) return;
        Bank.schedule(this);
        checking = true; named();
        android.content.Context c = getApplicationContext();
        // Отдельный поток: банк отвечает раз в минуту, а сверка с компьютером ждать не должна.
        new Thread(() -> {
            String bad = null; int n = 0;
            try { n = Bank.sync(c); } catch (Exception e) { bad = e.getMessage() != null && e.getMessage().startsWith("Банк") ? e.getMessage() : "Нет связи с банком"; }
            String why = bad; int got = n;
            runOnUiThread(() -> { checking = false; if (isDestroyed()) return; named(); if (got > 0 || Money.waiting(this)) { read(); sync(); } if (ask) android.widget.Toast.makeText(this, why != null ? why : got > 0 ? "Новых записей: " + got : "Новых операций нет", android.widget.Toast.LENGTH_LONG).show(); });
        }).start();
    }
    private void bank() {
        if (Bank.on(this) && !Bank.denied(this)) {
            new AlertDialog.Builder(this).setTitle("monobank").setMessage(Bank.status(this) + ".\n\nТраты записываются сами примерно раз в полчаса и когда вы открываете этот экран.")
                    .setPositiveButton("Проверить", (d, w) -> fromBank(true)).setNegativeButton("Закрыть", null)
                    .setNeutralButton("Отключить", (d, w) -> { Bank.disconnect(this); named(); android.widget.Toast.makeText(this, "Отключено. Прежние записи остались", android.widget.Toast.LENGTH_LONG).show(); }).show();
            return;
        }
        LinearLayout f = column(); f.setPadding(dp(20), dp(4), dp(20), 0);
        f.addView(text("1. Откройте кабинет monobank и войдите через приложение банка.\n2. Создайте личный токен. Платежи для него не включайте.\n3. Вставьте токен сюда.\n\nТокен хранится на этом телефоне в зашифрованном виде и отправляется только банку. С ним NeoRing читает операции, переводить деньги она не умеет.", 14, SOFT));
        put(f, button("Открыть кабинет monobank", LINE, () -> { try { startActivity(new android.content.Intent(android.content.Intent.ACTION_VIEW, android.net.Uri.parse("https://api.monobank.ua/"))); } catch (android.content.ActivityNotFoundException e) { status.setText("На телефоне нет браузера."); } }), 10);
        EditText e = field(f, "Токен", 200); e.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_PASSWORD);
        ScrollView s = new ScrollView(this); s.addView(f);
        AlertDialog d = new AlertDialog.Builder(this).setTitle("Траты из monobank").setView(s).setPositiveButton("Подключить", null).setNegativeButton("Отмена", null).create();
        d.getWindow().addFlags(android.view.WindowManager.LayoutParams.FLAG_SECURE);
        d.show();
        Button ok = d.getButton(AlertDialog.BUTTON_POSITIVE);
        ok.setOnClickListener(x -> {
            String t = e.getText().toString().trim();
            if (!t.matches("[A-Za-z0-9_\\-]{20,200}")) { e.setError("Это не похоже на токен"); return; }
            ok.setEnabled(false); ok.setText("Проверяю…");
            java.util.Set<String> own = new java.util.HashSet<>();
            new Thread(() -> {
                List<Bank.Account> l = null; String bad = null;
                try { l = Bank.accounts(t, own); if (l.isEmpty()) bad = "Гривневых карт не нашлось"; } catch (Exception q) { bad = q.getMessage() != null && q.getMessage().startsWith("Банк") ? q.getMessage() : "Нет связи с банком"; }
                List<Bank.Account> got = l; String why = bad;
                runOnUiThread(() -> { if (isDestroyed()) return; ok.setEnabled(true); ok.setText("Подключить"); if (why != null) { e.setError(why); return; } d.dismiss(); cards(t, got, own); });
            }).start();
        });
    }
    private void cards(String token, List<Bank.Account> l, java.util.Set<String> own) {
        String[] n = new String[l.size() + 1]; boolean[] on = new boolean[n.length];
        for (int i = 0; i < l.size(); i++) { n[i] = l.get(i).name; on[i] = l.get(i).use; }
        n[l.size()] = "Записывать и поступления";
        AlertDialog d = new AlertDialog.Builder(this).setTitle("С каких карт брать траты").setMultiChoiceItems(n, on, (q, i, v) -> on[i] = v).setPositiveButton("Готово", null).setNegativeButton("Отмена", null).show();
        d.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(x -> {
            List<Bank.Account> use = new ArrayList<>();
            for (int i = 0; i < l.size(); i++) if (on[i]) use.add(l.get(i));
            if (use.isEmpty()) { android.widget.Toast.makeText(this, "Выберите хотя бы одну карту", android.widget.Toast.LENGTH_SHORT).show(); return; }
            d.dismiss();
            try { Bank.connect(this, token, use, own, on[l.size()]); } catch (Exception e) { status.setText("Телефон не смог сохранить токен."); return; }
            fromBank(false);
            new AlertDialog.Builder(this).setMessage("Подключено. Траты, сделанные с этой минуты, будут сами попадать в расходы." + (Money.sign(all).equals("₴") ? "" : "\n\nСейчас у вас выбрана валюта " + Money.sign(all) + ", а банк присылает гривны. Поменяйте валюту на ₴.")).setPositiveButton("Понятно", null).show();
        });
    }
    private void change(String kind, long cents, String text, LocalDate d) {
        try { Money.add(this, kind, cents, text, d.toString()); read(); sync(); } catch (IOException e) { status.setText("Не сохранилось: " + e.getMessage()); }
    }
    private void add(String kind) {
        long v = Money.parse(sum.getText().toString());
        if (v <= 0) { sum.setError("Напишите сумму числом, например 85 или 1 200,50"); sum.requestFocus(); return; }
        if (today) day = LocalDate.now();
        shown = YearMonth.from(day);
        String t = note.getText().toString().trim();
        sum.setText(""); note.setText(""); sum.setError(null);
        change(kind, v, t, day);
    }
    private void real() {
        LinearLayout f = column(); f.setPadding(dp(20), dp(4), dp(20), 0);
        f.addView(text("Напишите, сколько денег у вас сейчас на самом деле. Разница запишется как уточнение.", 14, SOFT));
        EditText e = field(f, "Сумма", 24); e.setRawInputType(InputType.TYPE_CLASS_PHONE);
        AlertDialog d = new AlertDialog.Builder(this).setTitle("Сколько есть").setView(f).setPositiveButton("Сохранить", null).setNegativeButton("Отмена", null).show();
        d.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(x -> {
            long v = Money.parse(e.getText().toString());
            if (v < 0) { e.setError("Напишите сумму числом"); return; }
            d.dismiss();
            long diff = v - Money.total(all);
            if (diff != 0) { shown = YearMonth.now(); change("fix", diff, "", LocalDate.now()); }
        });
    }
    private void currency() { new AlertDialog.Builder(this).setTitle("Валюта").setItems(SIGNS, (d, i) -> { if (!SIGNS[i].equals(Money.sign(all))) change("cur", 0, SIGNS[i], LocalDate.now()); }).show(); }
    private void when() {
        String[] n = new String[31]; LocalDate from = LocalDate.now();
        for (int i = 0; i < n.length; i++) n[i] = named(from.minusDays(i));
        new AlertDialog.Builder(this).setTitle("Когда").setItems(n, (d, i) -> { today = i == 0; day = from.minusDays(i); date.setText(named(day)); }).show();
    }
    private static String title(JSONObject o) { String t = o.optString("text"); return !t.isEmpty() ? t : o.optString("kind").equals("fix") ? "Уточнение суммы" : o.optString("kind").equals("in") ? "Доход" : "Расход"; }
    private void draw() {
        String c = Money.sign(all), m = shown.toString();
        sign.setText(c); sign.setContentDescription("Валюта " + c); total.setText(Money.say(Money.total(all), c)); date.setText(named(day));
        String name = shown.format(DateTimeFormatter.ofPattern("LLLL yyyy", RU)); month.setText(name.substring(0, 1).toUpperCase(RU) + name.substring(1));
        List<JSONObject> now = new ArrayList<>(); long in = 0, out = 0;
        for (JSONObject o : all) if (Money.live(o) && !o.optString("kind").equals("cur") && o.optString("day").startsWith(m)) { now.add(o); if (o.optString("kind").equals("in")) in += o.optLong("cents"); else if (o.optString("kind").equals("out")) out += o.optLong("cents"); }
        now.sort((a, b) -> { int k = b.optString("day").compareTo(a.optString("day")); return k != 0 ? k : Long.compare(b.optLong("changed"), a.optLong("changed")); });
        sums.setText("Доходы " + Money.say(in, c) + "   ·   Расходы " + Money.say(out, c));
        list.removeAllViews();
        String last = "";
        for (JSONObject o : now.subList(0, Math.min(400, now.size()))) {
            String d = o.optString("day");
            if (!d.equals(last)) { last = d; String s; try { s = named(LocalDate.parse(d)); } catch (java.time.DateTimeException e) { s = d; } put(list, text(s, 13, DIM), 14); }
            long v = Money.effect(o); String sum = (v > 0 ? "+" : "") + Money.say(v, c);
            LinearLayout r = row(list, 6); r.setBackground(Look.soft(this, BOX, LINE)); r.setPadding(dp(16), dp(13), dp(16), dp(13)); r.setGravity(Gravity.CENTER_VERTICAL);
            r.addView(text(title(o) + (o.optString("bank").equals("mono") ? "  · моно" : o.optString("source").equals("pay") ? "  · оплата" : ""), 15.5f, 0xFFFFFFFF), new LinearLayout.LayoutParams(0, -2, 1));
            TextView t = text(sum, 16, o.optString("kind").equals("fix") ? CY : v > 0 ? PLUS : MINUS); t.setPadding(dp(10), 0, 0, 0); r.addView(t);
            r.setContentDescription(title(o) + ", " + sum + ". Нажмите, чтобы удалить");
            r.setOnClickListener(x -> new AlertDialog.Builder(this).setTitle(title(o)).setMessage(sum + ". Удалить эту запись на телефоне и компьютере?").setPositiveButton("Удалить", (q, w) -> { try { Money.delete(this, o.optString("id")); read(); sync(); } catch (IOException e) { status.setText("Не сохранилось: " + e.getMessage()); } }).setNegativeButton("Оставить", null).show());
        }
        if (now.isEmpty()) put(list, text("В этом месяце записей нет", 14, DIM), 14);
        else if (now.size() > 400) put(list, text("Показаны последние 400 записей", 13, DIM), 10);
    }
}
