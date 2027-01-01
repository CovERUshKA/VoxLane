# SharedMic V1 wire format

[English quick start](README.md) · [Инструкция на русском](README.ru.md)

V1 is a Windows local, duplex named pipe in **byte mode**. All integers and IEEE 754 floats are little-endian. There is no text preamble, length delimiter, WAV header or per-packet timestamp.

## Connection

Open `\\.\pipe\MixDeck.Shared.V1.<sessionId>` for reading and writing. Substitute the current process's decimal Windows session ID, such as `1`. The .NET client uses server `.` and the bare pipe name. Use the same Windows account, session and elevation as the running hub. A hub supports up to 16 concurrent connections. One connection represents one source.

Read the first complete 16-byte status record before sending audio. Verify the magic and continue reading status records while connected, including during idle periods. A read can split or combine records. Loop until you have exactly the requested number of bytes. Serialize writes from a single client. The hub does not echo the original microphone, voice or other clients' PCM.

## Client to hub

Each audio packet consists of this 16-byte header followed by exactly `count × 4` bytes of mono PCM.

| Offset | Type | Field | Value |
|---:|---|---|---|
| 0 | int32 | count | 1 to 4,800 mono samples, or 0 to flush this source |
| 4 | float32 | gain | Source gain in [0, 1] |
| 8 | float32 | dry | Original microphone gain in [0, 1] |
| 12 | uint32 | controls | Role and optional ducking settings |
| 16 | float32[count] | PCM | Mono 48,000 Hz, each sample in [−1, 1] |

**Controls** use the following bit layout.

| Bits | Meaning |
|---|---|
| 0–7 | Reduction in percent, 0 to 100. Zero disables ducking. |
| 8–15 | Absolute threshold in dBFS, 20 to 60. Use 36 for −36 dBFS. |
| 16–28, 31 | Reserved. Send zero. |
| 29 | Music source, `MixRole.MixDeck` = `0x20000000` |
| 30 | Processed speech, `MixRole.Voice` = `0x40000000` |

Use at most one role bit. Both bits clear means `General`. For 70% music reduction triggered at −36 dBFS, send `0x20002446`. Invalid counts or gain values can disconnect the client. A zero-count header still needs valid gain fields and has no payload.

Use 480 samples every 10 ms for interactive audio. Send in real time. V1 queues prioritize recent audio and can discard old samples under load. A zero-count packet empties the source queue but leaves the connection open. Closing the pipe removes the source.

## Hub to client

Status arrives immediately after connection and roughly every 100 ms thereafter. There is no acknowledgment per audio packet. Each status record is exactly 16 bytes.

| Offset | Type | Meaning |
|---:|---|---|
| 0 | uint32 | `0x3148554D`, bytes `4D 55 48 31` in wire order |
| 4 | uint32 | Flags and quantized shared voice peak |
| 8 | float32 | Output peak, 0 to 1 |
| 12 | float32 | Remaining music gain, 0 to 1. Unity is 1. |

Read `flags` as unsigned. Bit 0 indicates recent capture effect activity. Bit 1 indicates that the hub is publishing and the effect recently mixed audio. Bit 2 indicates an active processed voice source, including its short drain interval. Bits 3 through 15 are reserved. Calculate voice peak as `(flags >> 16) / 65535.0`. These values describe the whole hub. They do not prove that the game is transmitting to other players.

## Processing order

1. Apply each source's gain. Sum the Voice sources into one bus and measure its peak and block power.
2. Use pre-fader voice power to trigger each opted-in background source's reduction above its threshold. This applies to MixDeck and General sources with ducking enabled. The hub uses a 20 ms attack and 200 ms release with a short hold. Apply the product of active MixDeck dry gains to the voice bus.
3. Add music and independent sources, then limit the combined signal. The effective original microphone gain is the product of every active source's dry gain.
4. While processed speech triggers attenuation, the hub bypasses native ducking to avoid attenuating the speech itself. During silence the installed effect can resume ducking from the original microphone if enabled. A connected Voice stream can stay active during silence. The Voice activity flag alone does not mean that speech exceeded the threshold.

Treat a disconnect, incompatible magic or missing status for about two seconds as a failed connection. Dispose and reconnect once the hub is available. The [Python implementation](samples/python/sharedmic.py) shows exact packet encoding. The [isolated receiver](tests/Smoke/Program.cs) exercises partial reads and validates the control fields.
