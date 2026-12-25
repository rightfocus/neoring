package com.neoring.phone;

import android.annotation.TargetApi;
import android.app.Activity;
import android.app.PendingIntent;
import android.appwidget.AppWidgetManager;
import android.appwidget.AppWidgetProvider;
import android.content.Context;
import android.content.Intent;
import android.media.AudioManager;
import android.os.Build;
import android.os.Bundle;
import android.util.SizeF;
import android.util.TypedValue;
import android.view.KeyEvent;
import android.widget.RemoteViews;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.Map;

/** Постоянная панель на домашнем экране. Кнопки листаются пальцем вправо и влево. */
public class Widget extends AppWidgetProvider {
    private static final class Item {
        final int icon, key; final String name, screen;
        Item(int icon, String name, String screen, int key) { this.icon = icon; this.name = name; this.screen = screen; this.key = key; }
    }
    /** Во столько раз крупнее нарисован список: см. widget_scroll, числа должны совпадать. */
    private static final int ZOOM = 1;
    private static final Item[] ITEMS = {
            new Item(R.drawable.ic_mic, "Голос", "RingVoice", 0), new Item(R.drawable.ic_tile, "Кольцо", "RingActivity", 0), new Item(R.drawable.ic_memory, "Память", "MemoryActivity", 0),
            new Item(R.drawable.ic_server, "Сервер", "ServerActivity", 0), new Item(R.drawable.ic_mouse, "Пульт", "RemoteActivity", 0), new Item(R.drawable.ic_spaces, "Области", "SpacesActivity", 0),
            new Item(R.drawable.ic_camera, "Камера", "CameraActivity", 0), new Item(R.drawable.ic_link, "Девайсы", "SetupActivity", 0),
            new Item(R.drawable.ic_music, "Музыка", null, KeyEvent.KEYCODE_MEDIA_PLAY_PAUSE), new Item(R.drawable.ic_next, "Дальше", null, KeyEvent.KEYCODE_MEDIA_NEXT)};

    @Override public void onUpdate(Context c, AppWidgetManager m, int[] ids) { for (int id : ids) draw(c, m, id, m.getAppWidgetOptions(id)); }
    @Override public void onAppWidgetOptionsChanged(Context c, AppWidgetManager m, int id, Bundle b) { draw(c, m, id, b); }

    private static void draw(Context c, AppWidgetManager m, int id, Bundle b) {
        if (Build.VERSION.SDK_INT < 31) { m.updateAppWidget(id, plain(c)); return; }
        Map<SizeF, RemoteViews> all = new HashMap<>();
        ArrayList<SizeF> sizes = b.getParcelableArrayList(AppWidgetManager.OPTION_APPWIDGET_SIZES);
        if (sizes != null) for (SizeF s : sizes) if (all.size() < 8) all.put(s, line(c, s.getWidth(), s.getHeight()));
        int w = b.getInt(AppWidgetManager.OPTION_APPWIDGET_MIN_WIDTH), h = b.getInt(AppWidgetManager.OPTION_APPWIDGET_MAX_HEIGHT);
        m.updateAppWidget(id, all.isEmpty() ? line(c, w > 0 ? w : 300, h > 0 ? h : 64) : new RemoteViews(all));
    }

    /** Одна линия, листается вправо и влево. Следующая кнопка видна наполовину, чтобы было понятно, что дальше есть ещё. */
    @TargetApi(31) private static RemoteViews line(Context c, float w, float h) {
        w -= 16; h -= 6;
        float cell = Math.min(w / ((int) (w / 70) + .5f), 90);
        RemoteViews.RemoteCollectionItems.Builder rows = new RemoteViews.RemoteCollectionItems.Builder().setHasStableIds(true).setViewTypeCount(1);
        for (int n = 0; n < ITEMS.length; n++) {
            Item t = ITEMS[n];
            RemoteViews v = new RemoteViews(c.getPackageName(), R.layout.widget_item);
            v.setViewLayoutHeight(R.id.cell, cell * ZOOM, TypedValue.COMPLEX_UNIT_DIP);
            v.setImageViewResource(R.id.icon, t.icon);
            v.setInt(R.id.icon, "setColorFilter", n == 0 ? 0xFFFFFFFF : 0xFF22E6FF);
            v.setInt(R.id.icon, "setBackgroundResource", n == 0 ? R.drawable.widget_mic3 : 0);
            v.setTextViewText(R.id.name, t.name);
            v.setContentDescription(R.id.item, "NeoRing: " + t.name);
            v.setOnClickFillInIntent(R.id.item, new Intent().putExtra("n", n));
            rows.addItem(n, v);
        }
        RemoteViews v = new RemoteViews(c.getPackageName(), R.layout.widget_scroll);
        v.setViewLayoutWidth(R.id.list, h * ZOOM, TypedValue.COMPLEX_UNIT_DIP);
        v.setViewLayoutHeight(R.id.list, w * ZOOM, TypedValue.COMPLEX_UNIT_DIP);
        v.setRemoteAdapter(R.id.list, rows.build());
        // Экран задан жёстко, домашний экран дописывает только номер кнопки. Поэтому намерение и должно быть изменяемым.
        v.setPendingIntentTemplate(R.id.list, PendingIntent.getActivity(c, 1, new Intent(c, Tap.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_MUTABLE));
        return v;
    }

    /** Android 9–11: пять кнопок без прокрутки, нужных для неё возможностей там нет. */
    private static RemoteViews plain(Context c) {
        RemoteViews v = new RemoteViews(c.getPackageName(), R.layout.widget);
        int[] ids = {R.id.voice, R.id.ring, R.id.memory, R.id.server, R.id.remote};
        for (int n = 0; n < ids.length; n++) {
            Intent i = new Intent().setClassName(c, "com.neoring.phone." + ITEMS[n].screen).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
            v.setOnClickPendingIntent(ids[n], PendingIntent.getActivity(c, ids[n], i, PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT));
        }
        return v;
    }

    /** Невидимый экран: принимает нажатие в сетке и сразу открывает нужное. Другим программам недоступен. */
    public static class Tap extends Activity {
        @Override protected void onCreate(Bundle b) {
            super.onCreate(b);
            int n = getIntent().getIntExtra("n", -1);
            if (n >= 0 && n < ITEMS.length) {
                Item t = ITEMS[n];
                if (t.screen != null) startActivity(new Intent().setClassName(this, "com.neoring.phone." + t.screen).putExtra("devices", true).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
                else {
                    AudioManager a = getSystemService(AudioManager.class);
                    a.dispatchMediaKeyEvent(new KeyEvent(KeyEvent.ACTION_DOWN, t.key)); a.dispatchMediaKeyEvent(new KeyEvent(KeyEvent.ACTION_UP, t.key));
                }
            }
            finish();
        }
    }
}
