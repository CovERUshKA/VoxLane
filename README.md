**English** · [Русский](README.ru.md) · [Deutsch](guide/readme/README.de.md) · [Español](guide/readme/README.es.md) · [Français](guide/readme/README.fr.md) · [Português (BR)](guide/readme/README.pt-BR.md) · [Українська](guide/readme/README.uk.md) · [简体中文](guide/readme/README.zh-CN.md) · [日本語](guide/readme/README.ja.md) · [한국어](guide/readme/README.ko.md)

# VoxLane

Use your Android phone as a Windows microphone and listen to your PC through headphones paired to the phone. Both directions work at the same time over your local network. No subscription, account or paid features. The apps and website follow the system language. Pick another language at the top of each screen.

[Website](https://coverushka.github.io/VoxLane/) · [Releases](https://github.com/CovERUshKA/VoxLane/releases/latest) · [Public API](SDK/README.md) · [Build guide](guide/Build.md)

<img src="docs/assets/windows.png" width="72%" alt="Windows voice controls and stereo return audio"> <img src="docs/assets/android.png" width="23%" alt="Android microphone and pairing controls">

**Appearance.** Use the theme control at the top of the app or website. The monitor follows the system, the sun selects light mode and the moon selects dark mode. Each app and browser saves its own choice. On Android, tap the theme icon in the header or open Theme next to Updates.

## Downloads

| Device | Choose one download |
| --- | --- |
| Windows 10/11 x64 | [Installer (VoxLane-Setup.exe)](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane-Setup.exe) or [Portable (VoxLane.exe)](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane.exe). Both include .NET, the Android installer and the microphone effect. |
| Android 8 or later | [APK](https://github.com/CovERUshKA/VoxLane/releases/latest/download/VoxLane.apk) |
| Developers | [SharedMic SDK and samples](https://github.com/CovERUshKA/VoxLane/releases/latest/download/SharedMic-SDK.zip) |

**Windows setup.** Run `VoxLane-Setup.exe`, choose the installation folder and follow the wizard. For the portable version, run `VoxLane.exe` directly.

Windows downloads are unsigned. In PowerShell, compare the SHA-256 from `Get-FileHash .\VoxLane-Setup.exe -Algorithm SHA256` with [the release checksums](https://github.com/CovERUshKA/VoxLane/releases/latest/download/SHA256SUMS.txt). If you installed VoxLane with an MSI, use the in-app updater. CI builds use a temporary Android signing key.

## In-app updates

On 1.0, install the current release once on each device using the links above. From 1.1 onwards, the apps check GitHub for stable releases about 15 seconds after opening and every six hours while open. To check now or disable automatic checks, open [Updates on Windows](guide/images/updates.png) or tap the [version under VoxLane on Android](guide/images/android-updates.png).

Choose **Download**, disconnect the audio session, then confirm installation on each device. Close MixDeck if it is using the shared helper. VoxLane automatically selects the right Windows package. Android may ask you to allow installation from VoxLane. You can revoke this permission afterwards. The microphone effect stays in place.

## First connection

1. Open VoxLane on the PC and connect the phone to the same trusted network. Ethernet on the PC is fine. If Windows prompts for firewall access, use your private network.
2. **Choose a game input.** Under **Game microphone**, choose the **APO** entry for an existing input with MixDeckMic v2. To set up the effect, use **APO settings → Select microphone and manage APO**. Choose the same recording device in your game. With VB-CABLE already installed, you can instead select **CABLE Output** in both places for phone audio alone.
3. Pair your earbuds to Android. For stereo, select **Phone** as the microphone. Turn on **Windows audio** on Android before connecting if you want PC sound.
4. Tap **Scan QR code** inside the Android app. Scan the [pairing screen](docs/assets/pairing.png), tap **Connect** and grant microphone access. Scan your own PC's live code. The screenshots use demo values.
5. On the PC, select the output playing the game under **Windows audio** and enable its switch. This copies everything playing on that output, including notifications. It does not silence the original device.

Use headphones to avoid feedback. Bluetooth call mode can reduce playback quality.

On Android 12 or later, choose **Phone** or **Bluetooth** before or during a session. Allow Nearby devices and enable calls for the headset. If it disconnects, VoxLane keeps the PC connection and switches to the phone mic and speaker. If the mic was muted, it stays muted. Reconnecting the headset restores Bluetooth unless you chose Phone. For stereo, use the phone mic.

## One-tap connection from Android (optional, 1.3.0)

1. With the phone disconnected, open [**Settings** in VoxLane on Windows](guide/images/startup.png). Enable **Start when I sign in to Windows** and **Minimize to system tray**. Under **Quick connect**, choose **Create QR code** to generate a separate code.
2. In VoxLane on Android, tap **Scan QR code**, scan that code and tap **Remember PC**. For Galaxy Buds, select the game’s audio output on the PC, enable **Send Windows audio** in VoxLane settings for the saved phone and turn on **Windows audio** on Android.
3. Tap **Connect** once, grant permissions and disconnect. Tap **Add Quick Settings tile** (Android 13+) or edit Quick Settings to add VoxLane manually. Tap the tile to connect, unlock if prompted and tap again to disconnect.

Keep the code private. If the PC’s IP changes, rescan the code from **Settings**. To cancel access, choose **Revoke access** there. To quit, right-click the tray icon and choose **Exit**.

## With MixDeck

VoxLane and [MixDeck 1.3+](https://github.com/CovERUshKA/MixDeck/releases/latest) install independently. Close any old single-client MixDeck before sharing. Leave an existing v2 effect attached. Run both apps as the same Windows user with the same elevation, preferably without administrator privileges.

In MixDeck enable sending audio to the microphone and **Auto ducking**. The speech detector follows the phone after gain and gate processing, before MixDeck's voice fader. Set reduction and threshold in MixDeck. When the phone is quiet, the effect can still respond to the original input. Local music playback has its own level.

**Mute behavior matters.** Ctrl+Alt+M toggles the phone contribution. Other sources can still be heard. Even if you excluded the original input in VoxLane, it returns when the phone is muted or disconnects. Use the game's mute control for full privacy.

## One effect, several apps

The compatible capture effect is shared by one Windows session. Up to 16 local sources send audio through a current-user named pipe. Either app can start the helper automatically. It exits after the last source disconnects. The SDK publishes PCM and reads status and levels. It does not supply raw microphone audio to clients.

- [Quickstart, NuGet package and C#](SDK/README.md)
- [Python example](SDK/samples/python/tone.py) · [Wire protocol](SDK/PROTOCOL.md) · [MIT license for the SDK](SDK/LICENSE)

The effect needs a compatible active capture endpoint with system effects enabled. Drivers with an occupied effect slot, raw capture and some exclusive paths can prevent processing. Setup avoids replacing a third-party effect. Changing the APO requires separate administrator confirmation and restarts Windows Audio. Removing the application leaves the shared effect in place. Remove it through its settings only when no app needs it.

## More information

See [troubleshooting](guide/Setup.md), [security and privacy](SECURITY.md), [build and test](guide/Build.md), [component notices](THIRD_PARTY_NOTICES.md) and [release history](CHANGELOG.md).
