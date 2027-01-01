# Privacy and security

- Use your own trusted LAN. Allow the PC listener on a private network only. Do not forward its ports on a router. TCP 46781 carries microphone and optional playback data over TLS. The in-app QR supplies the connection secret and the expected server certificate fingerprint. Manual entry of a six-digit PIN lacks that pinned identity. Treat the live QR, IP and PIN as private.
- **Saved PCs are optional.** Windows Settings creates a separate long-lived QR code. Anyone who copies it can connect as a trusted phone. Never post it, stream it or include it in a screenshot. Windows protects the profile with current-user DPAPI. Android stores one encrypted record using Android Keystore. Neither the regular pairing QR nor the six-digit PIN is saved. The hidden receiver accepts only saved credentials for new connections.
- **Revoke access** in Windows Settings to disconnect the phone and invalidate every copy of the trusted code. Forgetting a PC on Android deletes only that phone's local record. Revoking is especially important after losing a phone. After a LAN address change, show the trusted QR again and scan it on your phone.
- The Android tile requires a tap to start. Windows sign-in starts a receiver, never the phone microphone. Persistent playback permission is separate and off by default. It applies only to the trusted code, the selected output and a phone requesting audio. Anyone with that code can receive the entire output if allowed.
- The separate, optional one-time setup screen shares the APK over local HTTP on TCP 46782 for up to five minutes. Prefer the HTTPS GitHub release or a USB transfer when in doubt. No pairing secret is required for the release APK.
- Return audio copies the entire selected playback endpoint. All audio routed to an enabled CABLE Input can be heard in the game. Stop sending audio before switching to speakers or handling a private call.
- Muting the phone leaves other sources alone and restores the original microphone. Use the game's mute switch to silence the whole input.
- The local hub accepts clients in the same Windows account, session and elevation context. Any program with that access may feed sound or read meters. Use trusted local software. The API does not provide a raw microphone stream. The capture effect and its shared ring are installed at system level.
- The optional capture effect is shared across applications. Setup and removal require explicit administrator confirmation and interrupt Windows audio. The MSI only installs the desktop app.
- Both apps check for stable releases on GitHub over HTTPS. GitHub receives ordinary network request details including your IP address. These requests contain no microphone data, device list, QR code or pairing PIN. You can turn off checks in Updates. Download and installation require confirmation. Release checksums depend on the integrity of the GitHub repository. Windows packages are unsigned. Android also checks the signing certificate against the installed app.
- Use [private vulnerability reporting](https://github.com/CovERUshKA/VoxLane/security/advisories/new) for security issues. Include your app and OS versions. Do not publish live connection details, keys, private recordings or personal diagnostics.

See the [maintenance guide](MAINTENANCE.md) for dependency updates and review rules.

## Кратко

Работайте в своей домашней сети. Предпочтите QR-код в приложении и держите его в секрете. Код установки APK и код подключения различаются. Звук выбранного выхода передаётся целиком, включая уведомления. При отключении голоса телефона исходный микрофон снова слышен. Чтобы выключить весь вход, используйте кнопку в игре.
