package com.neoring.phone;

import android.app.PendingIntent;
import android.appwidget.AppWidgetManager;
import android.appwidget.AppWidgetProvider;
import android.content.Context;
import android.content.Intent;
import android.widget.RemoteViews;

/** Постоянная панель на домашнем экране. */
public class Widget extends AppWidgetProvider {
    @Override public void onUpdate(Context c, AppWidgetManager m, int[] ids) {
        RemoteViews v = new RemoteViews(c.getPackageName(), R.layout.widget);
        String p = "com.neoring.phone.";
        go(c, v, R.id.voice, p + "RingVoice"); go(c, v, R.id.ring, p + "RingActivity"); go(c, v, R.id.memory, p + "MemoryActivity"); go(c, v, R.id.server, p + "ServerActivity"); go(c, v, R.id.remote, p + "RemoteActivity");
        m.updateAppWidget(ids, v);
    }
    private static void go(Context c, RemoteViews v, int id, String activity) {
        Intent i = new Intent().setClassName(c, activity).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
        v.setOnClickPendingIntent(id, PendingIntent.getActivity(c, id, i, PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT));
    }
}
