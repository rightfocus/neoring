package com.neoring.phone;

import android.app.Activity;
import android.content.ContentResolver;
import android.content.Context;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.ImageDecoder;
import android.net.Uri;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.widget.Toast;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.List;

/** «Поделиться → NeoRing»: картинка или текст из любой программы попадает в общую память. */
public class Share extends Activity {
    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        Intent i = getIntent();
        List<Uri> uris = new ArrayList<>();
        if (Intent.ACTION_SEND_MULTIPLE.equals(i.getAction())) { List<Uri> l = i.getParcelableArrayListExtra(Intent.EXTRA_STREAM); if (l != null) uris.addAll(l); }
        else { Uri u = i.getParcelableExtra(Intent.EXTRA_STREAM); if (u != null) uris.add(u); }
        CharSequence text = i.getCharSequenceExtra(Intent.EXTRA_TEXT);
        Context c = getApplicationContext();
        if (!uris.isEmpty()) {
            // Читаем до закрытия окна: вместе с ним система отзывает доступ к чужим файлам.
            try { for (Uri u : uris) uri(c, u); send(c); }
            catch (IOException | RuntimeException e) { toast(c, "Не удалось добавить картинку"); }
        } else if (text != null && text.length() > 0) text(c, text.toString());
        else toast(c, "Здесь нет картинки или текста");
        finish();
    }

    static void toast(Context c, String s) { new Handler(Looper.getMainLooper()).post(() -> Toast.makeText(c, s, Toast.LENGTH_LONG).show()); }

    /** Ставит картинку в очередь. PNG и JPEG без изменений, остальное превращается в JPEG. */
    static void uri(Context c, Uri u) throws IOException {
        // Только чужие content://: иначе программа могла бы попросить нас отправить наш же внутренний файл.
        if (!ContentResolver.SCHEME_CONTENT.equals(u.getScheme()) || "com.neoring.phone.files".equals(u.getAuthority())) throw new IOException("Недопустимый адрес");
        ByteArrayOutputStream o = new ByteArrayOutputStream();
        try (InputStream in = c.getContentResolver().openInputStream(u)) {
            if (in == null) throw new IOException("Нет файла");
            byte[] b = new byte[65536];
            for (int n; (n = in.read(b)) > 0; ) { o.write(b, 0, n); if (o.size() > 60 << 20) throw new IOException("Файл больше 60 МБ"); }
        }
        byte[] d = o.toByteArray();
        if (d.length > 4 && (d[0] & 255) == 0x89 && d[1] == 'P') Outbox.remember(c, d, ".png");
        else if (d.length > 4 && (d[0] & 255) == 0xFF && (d[1] & 255) == 0xD8) Outbox.remember(c, d, ".jpg");
        else {
            Bitmap b = ImageDecoder.decodeBitmap(ImageDecoder.createSource(java.nio.ByteBuffer.wrap(d)), (x, y, z) -> x.setAllocator(ImageDecoder.ALLOCATOR_SOFTWARE));
            ByteArrayOutputStream j = new ByteArrayOutputStream();
            b.compress(Bitmap.CompressFormat.JPEG, 92, j);
            Outbox.remember(c, j.toByteArray(), ".jpg");
        }
    }
    static void image(Context c, Bitmap b) {
        if (b == null) { toast(c, "Эту программу нельзя снимать"); return; }
        new Thread(() -> {
            try {
                ByteArrayOutputStream o = new ByteArrayOutputStream();
                b.compress(Bitmap.CompressFormat.PNG, 100, o);
                Outbox.remember(c, o.toByteArray(), ".png");
                send(c);
            } catch (IOException e) { toast(c, "Не удалось сохранить снимок"); }
        }).start();
    }
    static void text(Context c, String s) {
        try { Outbox.remember(c, s.getBytes(StandardCharsets.UTF_8), ".txt"); send(c); }
        catch (IOException e) { toast(c, "Не удалось сохранить текст"); }
    }
    static void send(Context c) {
        new Thread(() -> { String e = Outbox.flush(c); toast(c, e == null ? "Добавлено в общую память" : "Отправлю позже: " + e); }).start();
    }
}
