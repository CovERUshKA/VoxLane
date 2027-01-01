package io.voxlane.mic;

/** Bounded, single-consumer queue. Never wait for an Android driver on the network thread. */
final class AudioFrames {
    private final byte[][] blocks = new byte[3][16384];
    private final int[] sizes = new int[blocks.length];
    private int head, size;
    private boolean reset, closed;

    synchronized void offer(byte[] pcm, int count) {
        if (closed) return;
        int slot = (head + size) % blocks.length;
        System.arraycopy(pcm, 0, blocks[slot], 0, count);
        sizes[slot] = count;
        if (size == blocks.length) head = (head + 1) % blocks.length;
        else size++;
        notifyAll();
    }

    /** -1 stops the renderer, 0 releases its old track, positive counts are fresh audio. */
    synchronized int take(byte[] output) throws InterruptedException {
        while (!closed && !reset && size == 0) wait();
        if (closed) return -1;
        if (reset) {
            reset = false;
            return 0;
        }
        int count = sizes[head];
        System.arraycopy(blocks[head], 0, output, 0, count);
        head = (head + 1) % blocks.length;
        size--;
        return count;
    }

    synchronized boolean current() { return !closed && !reset; }

    synchronized void invalidate() {
        size = 0;
        reset = true;
        notifyAll();
    }

    synchronized void close() {
        closed = true;
        notifyAll();
    }
}
