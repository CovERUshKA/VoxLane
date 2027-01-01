package io.voxlane.mic;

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
import java.io.IOException;
import java.util.UUID;

/** Grants the installer read access to a single, already verified APK. */
public final class UpdateProvider extends ContentProvider {
    static final String MIME = "application/vnd.android.package-archive";
    private static final String BASE = "content://" + UpdateProtocol.APP + ".update/";
    private static final String FILE = "[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}\\.apk";

    private static File directory(Context context) {
        return new File(context.getCacheDir(), "updates");
    }

    static File stage(Context context) throws IOException {
        File dir = directory(context);
        if (!dir.isDirectory() && !dir.mkdir()) throw new IOException();
        File[] old = dir.listFiles();
        if (old != null) {
            for (File f : old) {
                if (f.getName().matches(FILE) || f.getName().endsWith(".part.apk")) f.delete();
            }
        }
        return File.createTempFile("update-", ".part.apk", dir);
    }

    static File publish(File temp) throws IOException {
        File apk = new File(temp.getParentFile(), UUID.randomUUID().toString() + ".apk");
        if (!temp.setReadOnly() || !temp.renameTo(apk)) throw new IOException();
        return apk;
    }

    static Uri uri(File file) {
        return Uri.parse(BASE + file.getName());
    }

    private File resolve(Uri uri) {
        String name = uri.getLastPathSegment();
        if (name == null || !name.matches(FILE) || !uri.toString().equals(BASE + name)) return null;
        File file = new File(directory(getContext()), name);
        return file.isFile() ? file : null;
    }

    @Override public boolean onCreate() { return true; }

    @Override public String getType(Uri uri) {
        return resolve(uri) != null ? MIME : null;
    }

    @Override public ParcelFileDescriptor openFile(Uri uri, String mode) throws FileNotFoundException {
        File apk = resolve(uri);
        if (apk == null || !"r".equals(mode)) throw new FileNotFoundException();
        return ParcelFileDescriptor.open(apk, ParcelFileDescriptor.MODE_READ_ONLY);
    }

    @Override public Cursor query(Uri uri, String[] columns, String selection, String[] args, String order) {
        File apk = resolve(uri);
        if (apk == null) return null;
        if (columns == null) columns = new String[]{OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE};
        MatrixCursor cursor = new MatrixCursor(columns, 1);
        MatrixCursor.RowBuilder row = cursor.newRow();
        for (String column : columns) {
            if (OpenableColumns.DISPLAY_NAME.equals(column)) row.add(UpdateProtocol.APK);
            else if (OpenableColumns.SIZE.equals(column)) row.add(apk.length());
            else row.add(null);
        }
        return cursor;
    }

    @Override public Uri insert(Uri uri, ContentValues values) { throw new UnsupportedOperationException(); }
    @Override public int update(Uri uri, ContentValues values, String where, String[] args) {
        throw new UnsupportedOperationException();
    }
    @Override public int delete(Uri uri, String where, String[] args) { throw new UnsupportedOperationException(); }
}
