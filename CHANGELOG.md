# Releases

## 1.2.1

- Fixed an Android startup crash when the app tried to configure the system bars before the window was ready. The main screen and QR scanner now use the icon colors defined by the selected theme.
- If 1.2.0 closes immediately, open the new APK from your browser or file manager and choose Update. Your settings are preserved.
- The Windows installer and portable app include the updated Android APK.

## 1.2.0

- Choose System, Light or Dark on Windows, Android and the website. System follows changes on the device. Manual choices are saved separately on each device and in each browser.
- Theme controls support all ten interface languages. Changing the theme does not require reconnecting the phone.

## 1.1.1

- Android keeps download sizes as 64-bit values and parses SHA-256 manifest entries in a single pass. Added tests for size limits, whitespace and incomplete entries.
- Both Windows builds include the updated Android installer. The shared microphone and its settings are unchanged.

## 1.1.0

- Automatic checks for stable releases on Windows and Android, manual refresh, download progress, cancellation and confirmed installation. The automatic check can be disabled independently on each device.
- Verify release asset size and SHA-256 against GitHub and the release manifest. Check Windows package identity and Android package name, version and signing certificate.
- Localized update screens and documentation in ten languages.
- Updated QRCoder and ZXing. Added release validation tests, dependency review and scheduled audits.

## 1.0.0

- Bidirectional Android microphone and Windows stereo playback on a local network. Pair by QR or enter the PC address and PIN.
- Phone or supported Bluetooth microphone, screen-off operation via a foreground service, gain, noise gate, latency selection and mute.
- Independent per-user Windows installer and portable app, each with a separate microphone effect setup. Support for compatible MixDeckMic v2 inputs and existing VB-CABLE installations.
- Shared playback and voice ducking in [MixDeck 1.3+](https://github.com/CovERUshKA/MixDeck/releases/latest). Open [SDK](SDK/README.md) with .NET and Python examples.
- Light desktop and mobile layouts, a simple microphone launcher icon and live input level display.
- Ten languages across Android, Windows and the website, with automatic selection and a saved manual choice.
