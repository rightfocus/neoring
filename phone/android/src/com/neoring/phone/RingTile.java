package com.neoring.phone;

import android.app.PendingIntent;
import android.content.Intent;
import android.os.Build;
import android.service.quicksettings.Tile;
import android.service.quicksettings.TileService;

/** Плитка «NeoRing» в шторке: открывает кольцо, а повторно закрывает его или завершает запись. */
public class RingTile extends TileService {
    @Override public void onStartListening() {
        Tile t = getQsTile();
        if (t == null) return;
        boolean rec = RecordService.state == RecordService.RECORDING;
        t.setState(rec ? Tile.STATE_ACTIVE : Tile.STATE_INACTIVE);
        t.setLabel(rec ? "Идёт запись" : "NeoRing");
        t.updateTile();
    }
    @SuppressWarnings("deprecation")
    @Override public void onClick() {
        Intent i = new Intent(this, RingActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_NO_ANIMATION);
        if (Build.VERSION.SDK_INT >= 34) startActivityAndCollapse(PendingIntent.getActivity(this, 0, i, PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT));
        else startActivityAndCollapse(i);
    }
}
