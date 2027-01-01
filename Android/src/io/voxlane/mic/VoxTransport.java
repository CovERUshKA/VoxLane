package io.voxlane.mic;

import java.io.BufferedInputStream;
import java.io.DataInputStream;
import java.io.EOFException;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.Socket;
import java.nio.charset.StandardCharsets;
import java.security.GeneralSecurityException;
import java.security.MessageDigest;
import java.security.cert.CertificateException;
import java.security.cert.X509Certificate;
import java.util.ArrayList;
import javax.net.ssl.SSLContext;
import javax.net.ssl.SSLSocket;
import javax.net.ssl.TrustManager;
import javax.net.ssl.X509TrustManager;

/** One connection per attempt. Pairing is kept in memory for the lifetime of a single session. */
final class VoxTransport implements AutoCloseable {
    interface Playback {
        void onAudio(byte[] pcm, int count) throws Failure;
    }

    static final class Failure extends Exception {
        final boolean temporary;
        Failure(String message) { this(message, false); }
        Failure(String message, boolean temporary) {
            super(message);
            this.temporary = temporary;
        }
    }

    static final class Pairing implements X509TrustManager {
        private final InetSocketAddress endpoint;
        private final String token;
        private byte[] fingerprint;
        private volatile boolean mismatch;

        Pairing(String host, String token, String fingerprint) throws Failure {
            endpoint = new InetSocketAddress(localAddress(host), 46781);
            if (fingerprint == null || fingerprint.isEmpty()) {
                if (token == null || !token.matches("[0-9]{6}"))
                    throw new Failure("invalid_pin");
            } else {
                if (token == null || !token.matches("[0-9a-f]{32}") || !fingerprint.matches("[0-9a-f]{64}"))
                    throw new Failure("rescan");
                this.fingerprint = new byte[32];
                for (int i = 0; i < 32; ++i)
                    this.fingerprint[i] = (byte)Integer.parseInt(fingerprint.substring(i * 2, i * 2 + 2), 16);
            }
            this.token = token;
        }

        private static InetAddress localAddress(String host) throws Failure {
            // Never resolve hostnames embedded in QR codes or send microphone data to public IPs.
            if (host != null && host.matches("[0-9]{1,3}(\\.[0-9]{1,3}){3}")) {
                String[] parts = host.split("\\.");
                byte[] octets = new byte[4];
                for (int i = 0; i < 4; ++i) {
                    int n = Integer.parseInt(parts[i]);
                    if (n > 255) throw new Failure("invalid_ip");
                    octets[i] = (byte)n;
                }
                try {
                    InetAddress ip = InetAddress.getByAddress(octets);
                    if (ip.isSiteLocalAddress() || ip.isLinkLocalAddress() || ip.isLoopbackAddress()) return ip;
                } catch (IOException ignored) { }
            }
            throw new Failure("invalid_ip");
        }

        @Override public synchronized void checkServerTrusted(X509Certificate[] chain, String authType)
                throws CertificateException {
            if (chain == null || chain.length == 0) throw new CertificateException("Missing certificate");
            try {
                byte[] presented = MessageDigest.getInstance("SHA-256").digest(chain[0].getEncoded());
                // Manual pairing trusts the first TLS identity on the user's LAN. A QR code pins
                // the expected certificate up front. Never accept a change on reconnect.
                if (fingerprint == null) fingerprint = presented;
                if (!MessageDigest.isEqual(fingerprint, presented)) {
                    mismatch = true;
                    throw new CertificateException("Different receiver");
                }
            } catch (GeneralSecurityException ex) {
                throw new CertificateException(ex);
            }
        }

        @Override public void checkClientTrusted(X509Certificate[] chain, String type) throws CertificateException {
            throw new CertificateException("Server authentication only");
        }
        @Override public X509Certificate[] getAcceptedIssuers() { return new X509Certificate[0]; }
    }

    private final Socket raw = new Socket();
    private OutputStream out;
    private volatile long lastWrite;
    private final byte[] silence = { 0, 0 };
    private byte[] packet;
    private volatile Failure playbackFailure;

    void connect(Pairing pairing, int rate, Playback playback) throws IOException, Failure {
        raw.setTcpNoDelay(true);
        raw.setSendBufferSize(8192);
        raw.connect(pairing.endpoint, 3200);
        raw.setSoTimeout(4000);
        SSLSocket tls;
        try {
            SSLContext context = SSLContext.getInstance("TLS");
            context.init(null, new TrustManager[]{pairing}, null);
            tls = (SSLSocket)context.getSocketFactory().createSocket(raw,
                    pairing.endpoint.getAddress().getHostAddress(), pairing.endpoint.getPort(), true);
            ArrayList<String> protocols = new ArrayList<>();
            for (String p : tls.getSupportedProtocols())
                if ("TLSv1.3".equals(p) || "TLSv1.2".equals(p)) protocols.add(p);
            tls.setEnabledProtocols(protocols.toArray(new String[0]));
            tls.setSoTimeout(4000);
            tls.startHandshake();
        } catch (GeneralSecurityException | IOException ex) {
            if (pairing.mismatch) throw new Failure("changed_cert");
            if (ex instanceof IOException) throw (IOException)ex;
            throw new Failure("tls_failed");
        }
        out = tls.getOutputStream();
        InputStream in = tls.getInputStream();
        out.write(("VOX2 " + pairing.token + " " + rate + (playback == null ? " 0\n" : " 1\n"))
                .getBytes(StandardCharsets.US_ASCII));
        StringBuilder reply = new StringBuilder();
        for (;;) {
            int b = in.read();
            if (b < 0) throw new EOFException();
            if (b == '\n') break;
            if (b != '\r') reply.append((char)b);
            if (reply.length() > 16) throw new Failure("check_version");
        }
        switch (reply.toString()) {
            case "BUSY": throw new Failure("pc_busy", true);
            case "DENIED": throw new Failure("denied");
            case "OK": break;
            default: throw new Failure("check_version");
        }

        packet = new byte[2 + 2 * (rate / 100)];
        lastWrite = System.nanoTime();
        Thread watcher = new Thread(() -> receive(in, playback), "VoxLane-playback");
        watcher.setDaemon(true);
        watcher.start();
        // A Samsung audio driver can block startRecording or stop during a
        // profile change. Keep the receiver's four-second idle timer independent
        // of local I/O. Serialize silence with PCM so packets never interleave.
        Thread heartbeat = new Thread(this::keepAlive, "VoxLane-heartbeat");
        heartbeat.setDaemon(true);
        heartbeat.start();
    }

    private void keepAlive() {
        try {
            while (!raw.isClosed()) {
                Thread.sleep(500);
                synchronized (this) {
                    if (!raw.isClosed() && System.nanoTime() - lastWrite >= 500_000_000L)
                        sendMuted();
                }
            }
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
        } catch (IOException e) {
            close();
        }
    }

    private void receive(InputStream stream, Playback playback) {
        DataInputStream in = new DataInputStream(new BufferedInputStream(stream, 16384));
        byte[] pcm = new byte[16384];
        try {
            // SO_TIMEOUT handles lost downlink. The write timer also catches a blocked uplink.
            while (System.nanoTime() - lastWrite < 4_000_000_000L) {
                int tag = in.readUnsignedByte();
                if (tag == 1) continue;
                if (tag != 2 || playback == null) throw new IOException("Unexpected stream");
                int size = in.readUnsignedShort();
                if (size == 0 || size > pcm.length || (size & 3) != 0) throw new IOException("Bad PCM size");
                in.readFully(pcm, 0, size);
                playback.onAudio(pcm, size);
            }
        } catch (Failure e) {
            playbackFailure = e;
        } catch (IOException ignored) {
        } catch (RuntimeException e) {
            playbackFailure = new Failure("playback_failed");
        } finally {
            close();
        }
    }

    Failure playbackError() { return playbackFailure; }

    synchronized void sendMuted() throws IOException {
        out.write(silence);
        lastWrite = System.nanoTime();
    }

    /** One TLS write per 10 ms frame, BE byte count followed by little-endian PCM. */
    synchronized float send(short[] mono) throws IOException {
        int size = 2 * mono.length;
        packet[0] = (byte)(size >>> 8);
        packet[1] = (byte)size;
        int max = 0;
        for (int i = 0, p = 2; i < mono.length; ++i) {
            int sample = mono[i];
            packet[p++] = (byte)sample;
            packet[p++] = (byte)(sample >>> 8);
            max = Math.max(max, Math.abs(sample));
        }
        out.write(packet, 0, 2 + size);
        lastWrite = System.nanoTime();
        return max / 32768f;
    }

    @Override public void close() {
        // Closing the underlying socket interrupts both blocking TLS directions.
        try { raw.close(); } catch (IOException ignored) { }
    }
}
