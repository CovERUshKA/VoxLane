package io.voxlane.mic;

import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.InterruptedIOException;
import java.io.OutputStream;
import java.net.URI;
import javax.net.ssl.HttpsURLConnection;
import static io.voxlane.mic.UpdateProtocol.*;

/** One cancelable check or download. All network calls run off the UI thread. */
final class UpdateRequest {
    private volatile HttpsURLConnection connection;
    private volatile boolean stopped;

    void stop() {
        stopped = true;
        HttpsURLConnection active = connection;
        if (active != null) active.disconnect();
    }

    private void check() throws InterruptedIOException {
        if (stopped || Thread.currentThread().isInterrupted()) throw new InterruptedIOException();
    }

    byte[] read(Asset asset) throws IOException {
        ByteArrayOutputStream data = new ByteArrayOutputStream();
        transfer(asset, data, count -> {});
        return data.toByteArray();
    }

    void transfer(Asset asset, OutputStream output, Progress progress) throws IOException {
        URI url = URI.create(asset == null ? LATEST : asset.url);
        for (int hops = 0; hops <= 4; hops++) {
            check();
            HttpsURLConnection http = (HttpsURLConnection)url.toURL().openConnection();
            connection = http;
            try {
                check();
                http.setInstanceFollowRedirects(false);
                http.setConnectTimeout(10000);
                http.setReadTimeout(15000);
                http.setUseCaches(false);
                http.setRequestProperty("User-Agent", "VoxLane-Android");
                http.setRequestProperty("Accept-Encoding", "identity");
                if (asset == null) http.setRequestProperty("Accept", "application/vnd.github+json");
                int status = http.getResponseCode();
                if (status == 301 || status == 302 || status == 303 || status == 307 || status == 308) {
                    require(asset != null);
                    url = redirect(url, http.getHeaderField("Location"));
                    continue;
                }
                if (status != 200) throw new IOException();
                try (InputStream input = http.getInputStream()) {
                    copy(input, output, asset, http.getContentLengthLong(), count -> {
                        check();
                        progress.received(count);
                    });
                }
                check();
                return;
            } finally {
                connection = null;
                http.disconnect();
            }
        }
        throw new Invalid();
    }
}
