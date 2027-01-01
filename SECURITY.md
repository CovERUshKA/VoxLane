# Privacy and security

- Use your own trusted LAN. Allow the PC listener on a private network only. Do not forward its ports on a router. TCP 46781 carries microphone and optional playback data over TLS. The in-app QR supplies the connection secret and the expected server certificate fingerprint. Manual entry of a six-digit PIN lacks that pinned identity. Treat the live QR, IP and PIN as private.
- The separate, optional one-time setup screen shares the APK over local HTTP on TCP 46782 for up to five minutes. Prefer the HTTPS GitHub release or a USB transfer when in doubt. No pairing secret is required for the release APK.
- Return audio copies the entire selected playback endpoint. All audio routed to an enabled CABLE Input can be heard in the game. Stop sending audio before switching to speakers or handling a private call.
- Muting the phone leaves other sources alone and restores the original microphone. Use the game's mute switch to silence the whole input.
- The local hub accepts clients in the same Windows account, session and elevation context. Any program with that access may feed sound or read meters. Use trusted local software. The API does not provide a raw microphone stream. The capture effect and its shared ring are installed at system level.
- The optional capture effect is shared across applications. Setup and removal require explicit administrator confirmation and interrupt Windows audio. The MSI only installs the desktop app.
- If reporting a sensitive issue, use a private report to the repository owner when available. Do not publish live connection details, keys, private recordings or personal diagnostics.

## Кратко

Работайте в своей домашней сети. Предпочтите QR-код в приложении и держите его в секрете. Код установки APK и код подключения различаются. Звук выбранного выхода передаётся целиком, включая уведомления. При отключении голоса телефона исходный микрофон снова слышен. Чтобы выключить весь вход, используйте кнопку в игре.
