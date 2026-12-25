package com.neoring.phone;

import android.content.ContentProvider;
import android.content.ContentValues;
import android.content.Context;
import android.database.Cursor;
import android.database.MatrixCursor;
import android.net.Uri;
import android.os.ParcelFileDescriptor;
import android.provider.OpenableColumns;
import java.io.File;
import java.io.FileNotFoundException;

/** Отдаёт другим программам картинку, которую пользователь скопировал или которой поделился. Только чтение. */
public class Files extends ContentProvider {
    static File dir(Context c) { File d = new File(c.getCacheDir(), "shared"); d.mkdirs(); return d; }
    static Uri uri(File f) { return new Uri.Builder().scheme("content").authority("com.neoring.phone.files").appendPath(f.getName()).build(); }
    private File file(Uri u) throws FileNotFoundException {
        String n = u.getLastPathSegment();
        File f = n == null ? null : new File(dir(getContext()), new File(n).getName());
        if (f == null || !f.isFile()) throw new FileNotFoundException();
        return f;
    }
    @Override public boolean onCreate() { return true; }
    @Override public String getType(Uri u) { 
        String n = String.valueOf(u.getLastPathSegment()).toLowerCase(java.util.Locale.ROOT), t = android.webkit.MimeTypeMap.getSingleton().getMimeTypeFromExtension(n.substring(n.lastIndexOf('.') + 1));
        return t != null ? t : "application/octet-stream";
    }
    @Override public ParcelFileDescriptor openFile(Uri u, String mode) throws FileNotFoundException {
        if (!"r".equals(mode)) throw new SecurityException("Только чтение");
        return ParcelFileDescriptor.open(file(u), ParcelFileDescriptor.MODE_READ_ONLY);
    }
    @Override public Cursor query(Uri u, String[] p, String s, String[] a, String o) {
        String[] cols = p != null ? p : new String[]{OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE};
        MatrixCursor c = new MatrixCursor(cols);
        try {
            File f = file(u); Object[] row = new Object[cols.length];
            for (int i = 0; i < cols.length; i++) row[i] = OpenableColumns.DISPLAY_NAME.equals(cols[i]) ? f.getName() : OpenableColumns.SIZE.equals(cols[i]) ? (Object) f.length() : null;
            c.addRow(row);
        } catch (FileNotFoundException ignored) { }
        return c;
    }
    @Override public Uri insert(Uri u, ContentValues v) { throw new UnsupportedOperationException(); }
    @Override public int delete(Uri u, String s, String[] a) { throw new UnsupportedOperationException(); }
    @Override public int update(Uri u, ContentValues v, String s, String[] a) { throw new UnsupportedOperationException(); }
}
