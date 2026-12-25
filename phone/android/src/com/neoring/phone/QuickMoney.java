package com.neoring.phone;

import android.app.Activity;
import android.content.Intent;
import android.os.Bundle;
import android.text.InputFilter;
import android.text.InputType;
import android.view.Gravity;
import android.view.View;
import android.view.inputmethod.EditorInfo;
import android.widget.Button;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;
import java.io.IOException;
import java.time.LocalDate;
import java.util.List;
import org.json.JSONObject;

/** Быстрая запись из кольца: сумма, на что, расход или доход. Открывается поверх текущей программы. */
public class QuickMoney extends Activity {
    private static final int CY = Look.CY, MG = Look.MG, DIM = 0xFF8FB4C8, LINE = 0xFF2B5C74, BOX = 0xFF111A2B;
    private EditText sum, note;
    private TextView total;
    private boolean saved;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        LinearLayout card = new LinearLayout(this);
        card.setOrientation(LinearLayout.VERTICAL); card.setPadding(dp(20), dp(18), dp(20), dp(16)); card.setBackground(Look.sheet(this)); card.setClickable(true);
        total = new TextView(this); total.setTextSize(18); total.setTextColor(0xFFFFFFFF); card.addView(total);
        sum = field(card, "Сумма", 24); sum.setTextSize(24); sum.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS); sum.setRawInputType(InputType.TYPE_CLASS_PHONE); sum.setImeOptions(EditorInfo.IME_ACTION_NEXT);
        note = field(card, "На что или откуда, можно не писать", 200); note.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_CAP_SENTENCES); note.setImeOptions(EditorInfo.IME_ACTION_DONE);
        LinearLayout r = new LinearLayout(this);
        r.addView(button("− Расход", MG, () -> add("out")), new LinearLayout.LayoutParams(0, -2, 1));
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(0, -2, 1); p.leftMargin = dp(10);
        r.addView(button("+ Доход", CY, () -> add("in")), p);
        put(card, r, 14);
        put(card, button("Все записи", LINE, () -> { startActivity(new Intent(this, MoneyActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)); finish(); }), 10);
        ScrollView s = new ScrollView(this); s.addView(card);
        FrameLayout all = new FrameLayout(this); all.setFitsSystemWindows(true); all.setPadding(dp(16), dp(16), dp(16), dp(16)); all.setContentDescription("Закрыть"); all.setOnClickListener(v -> finish());
        all.addView(s, new FrameLayout.LayoutParams(Math.min(getResources().getDisplayMetrics().widthPixels - dp(32), dp(440)), -2, Gravity.CENTER));
        setContentView(all);
        getWindow().setLayout(-1, -1);
        sum.requestFocus();
    }
    @Override protected void onResume() {
        super.onResume();
        try { List<JSONObject> l = Money.all(this); total.setText("Сейчас у вас " + Money.say(Money.total(l), Money.sign(l))); } catch (IOException e) { total.setText(e.getMessage()); }
    }
    private void add(String kind) {
        if (saved) return; // двойное нажатие не должно записать дважды
        long v = Money.parse(sum.getText().toString());
        if (v <= 0) { sum.setError("Напишите сумму числом, например 85 или 1 200,50"); sum.requestFocus(); return; }
        try {
            Money.add(this, kind, v, note.getText().toString().trim(), LocalDate.now().toString());
            saved = true;
            List<JSONObject> l = Money.all(this); String c = Money.sign(l);
            Toast.makeText(this, (kind.equals("in") ? "Доход " : "Расход ") + Money.say(v, c) + " записан. Сейчас у вас " + Money.say(Money.total(l), c), Toast.LENGTH_LONG).show();
            finish();
        } catch (IOException e) { if (saved) finish(); else Toast.makeText(this, "Не сохранилось: " + e.getMessage(), Toast.LENGTH_LONG).show(); }
    }

    private int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }
    private void put(LinearLayout to, View v, int top) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(-1, -2); p.topMargin = dp(top); to.addView(v, p); }
    private EditText field(LinearLayout to, String hint, int max) {
        EditText e = new EditText(this);
        e.setHint(hint); e.setHintTextColor(DIM); e.setTextColor(0xFFFFFFFF); e.setTextSize(16); e.setSingleLine(); e.setBackground(Look.soft(this, BOX, LINE)); e.setPadding(dp(16), dp(12), dp(16), dp(12)); e.setFilters(new InputFilter[]{new InputFilter.LengthFilter(max)});
        put(to, e, 12);
        return e;
    }
    private Button button(String s, int line, Runnable r) {
        Button b = new Button(this);
        b.setText(s); b.setAllCaps(false); b.setTextSize(16); b.setTextColor(0xFFFFFFFF); b.setBackground(Look.soft(this, BOX, line)); b.setStateListAnimator(null); b.setMinHeight(dp(52));
        b.setOnClickListener(v -> r.run());
        return b;
    }
}
