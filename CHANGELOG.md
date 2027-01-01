# Releases

## 1.4.0

- Switch between Phone and Bluetooth microphones while connected on Android 12 and later. The live screen shows the selected route and reports when the headset is unavailable.
- Unplugging headphones keeps the same PC session. The phone microphone takes over and Windows audio can play through the phone speaker. Mute is preserved. Bluetooth resumes when the headset reconnects unless Phone was selected manually.
- Check the actual headset input after Android routes the call. Recover the recorder and playback independently, and keep the network connection alive through audio driver stalls.
- The Windows installer and portable app include the updated Android APK. The receiver protocol is unchanged.

## 1.3.1

- Install VoxLane with the standard Inno Setup wizard in ten languages. Choose a local folder, get a Start menu shortcut and optionally add a desktop shortcut.
- Keep the selected folder when updating from the app. The portable download and in-app updates for existing MSI installations remain available.
- The Android version number matches the desktop release. Android functionality is unchanged from 1.3.0.

## 1.3.0

- Start VoxLane at Windows sign-in, keep it in the notification area and restore the same window from the tray or Start menu. Both settings are optional.
- Pair once with a separate trusted QR code in Windows Settings. Save the PC on Android and use the VoxLane Quick Settings tile to connect or disconnect. A saved phone needs separate approval to receive Windows playback.
- Reduce idle memory use by loading uncompressed assemblies directly from the executable. The portable EXE is larger on disk. A hidden window skips meter rendering and QR generation. The voice mixer connects on the first audio frame and releases its client after five seconds without audio. The first frames can be lost while the mixer starts.
- Fix a second rotation of the QR camera preview, recalculate the crop when rotating the phone and test both types of QR code at all four orientations.
- Includes the Android 16 startup fix from 1.2.1.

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
