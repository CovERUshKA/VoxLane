package io.voxlane.mic;

import android.content.Context;
import android.os.Handler;
import android.os.Looper;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import java.io.DataInputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.security.GeneralSecurityException;
import java.security.KeyStore;
import java.util.Arrays;
import java.util.concurrent.LinkedBlockingQueue;
import java.util.concurrent.ThreadPoolExecutor;
import java.util.concurrent.TimeUnit;
import java.util.function.Consumer;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

/** One opt-in, certificate-pinned PC. No access to audio, the network or microphone permissions. */
final class TrustedPc {
    private static final String PROVIDER = "AndroidKeyStore", ALIAS = "io.voxlane.mic.trusted.v1";
    private static final byte[] AAD = ALIAS.getBytes(StandardCharsets.US_ASCII);
    private static final int IV_BYTES = 12, TAG_BITS = 128;
    // Serialize disk changes across activity instances. No waiting thread when idle.
    private static final ThreadPoolExecutor IO = new ThreadPoolExecutor(0, 1, 2, TimeUnit.SECONDS,
            new LinkedBlockingQueue<>(), task -> new Thread(task, "VoxLane-trust"));

    enum Event { LOADED, SAVED, FORGOTTEN, READ_ERROR, WRITE_ERROR, DELETE_ERROR }
    private final Context app;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private Consumer<Event> listener;
    private Event undelivered;
    Pairing saved;
    boolean busy, unreadable;

    TrustedPc(Context app) {
        this.app = app.getApplicationContext();
        run(Event.LOADED, null);
    }

    void observe(Consumer<Event> listener) {
        this.listener = listener;
        if (listener != null && undelivered != null) {
            Event event = undelivered;
            undelivered = null;
            listener.accept(event);
        }
    }

    void save(Pairing p) {
        if (p != null && p.trusted) run(Event.SAVED, p);
    }

    void forget() { run(Event.FORGOTTEN, null); }

    private void run(Event operation, Pairing requested) {
        if (busy) return;
        busy = true;
        IO.execute(() -> {
            try {
                File file = new File(app.getNoBackupFilesDir(), "trusted-pc.v1");
                Pairing result = requested;
                if (operation == Event.LOADED) result = read(file);
                else if (operation == Event.SAVED) write(file, requested);
                else erase(file);
                Pairing record = result;
                ui.post(() -> {
                    saved = record;
                    unreadable = false;
                    finish(operation);
                });
            } catch (GeneralSecurityException | IOException | RuntimeException e) {
                // Keystore trouble must never cause plaintext storage, a PIN fallback or a crash.
                ui.post(() -> {
                    if (operation == Event.LOADED) unreadable = true;
                    finish(operation == Event.LOADED ? Event.READ_ERROR :
                            operation == Event.SAVED ? Event.WRITE_ERROR : Event.DELETE_ERROR);
                });
            }
        });
    }

    private void finish(Event result) {
        busy = false;
        if (listener == null) undelivered = result;
        else listener.accept(result);
    }

    private static KeyStore store() throws GeneralSecurityException, IOException {
        KeyStore store = KeyStore.getInstance(PROVIDER);
        store.load(null);
        return store;
    }

    private static SecretKey key(boolean create) throws GeneralSecurityException, IOException {
        SecretKey existing = (SecretKey) store().getKey(ALIAS, null);
        if (existing != null) return existing;
        if (!create) throw new GeneralSecurityException();
        KeyGenerator generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, PROVIDER);
        generator.init(new KeyGenParameterSpec.Builder(ALIAS,
                KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
                .setKeySize(256).setBlockModes(KeyProperties.BLOCK_MODE_GCM)
                .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
                .setRandomizedEncryptionRequired(true).build());
        return generator.generateKey();
    }

    private static Pairing read(File file) throws IOException, GeneralSecurityException {
        if (!file.exists()) return null;
        long length = file.length();
        if (length <= IV_BYTES + TAG_BITS / 8 || length > IV_BYTES + TAG_BITS / 8 + 160)
            throw new IOException();
        byte[] record = new byte[(int)length];
        try (DataInputStream in = new DataInputStream(new FileInputStream(file))) {
            in.readFully(record);
            if (in.read() != -1) throw new IOException();
        }
        Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.DECRYPT_MODE, key(false), new GCMParameterSpec(TAG_BITS, record, 0, IV_BYTES));
        cipher.updateAAD(AAD);
        byte[] plain = cipher.doFinal(record, IV_BYTES, record.length - IV_BYTES);
        try {
            Pairing p = Pairing.parse(new String(plain, StandardCharsets.US_ASCII));
            if (p == null || !p.trusted) throw new GeneralSecurityException();
            return p;
        } finally { Arrays.fill(plain, (byte)0); }
    }

    private static void write(File file, Pairing p) throws IOException, GeneralSecurityException {
        Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
        cipher.init(Cipher.ENCRYPT_MODE, key(true)); // Keystore supplies a fresh IV.
        cipher.updateAAD(AAD);
        byte[] iv = cipher.getIV();
        if (iv == null || iv.length != IV_BYTES) throw new GeneralSecurityException();
        byte[] plain = p.trustedCode().getBytes(StandardCharsets.US_ASCII);
        byte[] encrypted;
        try { encrypted = cipher.doFinal(plain); }
        finally { Arrays.fill(plain, (byte)0); }
        File temp = new File(file.getPath() + ".new");
        try {
            try (FileOutputStream out = new FileOutputStream(temp)) {
                out.write(iv);
                out.write(encrypted);
                out.getFD().sync();
            }
            if (!temp.renameTo(file)) throw new IOException();
        } finally { temp.delete(); }
    }

    private static void erase(File file) throws GeneralSecurityException, IOException {
        File temp = new File(file.getPath() + ".new");
        if (temp.exists() && !temp.delete()) throw new IOException();
        if (file.exists() && !file.delete()) throw new IOException();
        store().deleteEntry(ALIAS);
    }
}
